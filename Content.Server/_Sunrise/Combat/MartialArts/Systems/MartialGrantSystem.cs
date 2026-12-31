using System.Linq;
using Content.Shared._Sunrise.Combat.MartialArts.Components;
using Content.Shared._Sunrise.Combat.MartialArts.Events;
using Content.Shared._Sunrise.Combat.MartialArts.Prototypes;
using Content.Shared._Sunrise.Combat.MartialArts.Systems;
using Content.Shared.Mind.Components;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Robust.Shared.Prototypes;

namespace Content.Server._Sunrise.Combat.MartialArts.Systems;

public sealed partial class MartialGrantSystem : EntitySystem
{
    [Dependency] private SharedMartialPrototypeSystem _styles = default!;
    [Dependency] private MobStateSystem _mobs = default!;

    private long _nextGrant;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<MartialKnowledgeComponent, MindRemovedMessage>(OnMindRemoved);
        SubscribeLocalEvent<MartialKnowledgeComponent, MindAddedMessage>(OnMindAdded);
        SubscribeLocalEvent<MartialKnowledgeComponent, MobStateChangedEvent>(OnStateChanged);
        SubscribeLocalEvent<PrototypesReloadedEventArgs>(OnPrototypesReloaded, after: [typeof(SharedMartialPrototypeSystem)]);
    }

    private void OnPrototypesReloaded(PrototypesReloadedEventArgs args)
    {
        if (!args.WasModified<MartialArtPrototype>() && !args.WasModified<MartialRulesPrototype>())
            return;

        var query = EntityQueryEnumerator<MartialKnowledgeComponent>();
        while (query.MoveNext(out var uid, out var knowledge))
        {
            foreach (var grant in knowledge.Grants.ToArray())
            {
                if (_styles.TryGetArt(grant.Style, out _))
                    continue;

                if (grant.Source is { } sourceUid && TryComp<SunriseGrantMartialArtComponent>(sourceUid, out var source))
                    source.Recipient = null;
                knowledge.Grants.Remove(grant);
            }

            RecomputeActive((uid, knowledge), !_mobs.IsAlive(uid));
        }
    }

    private void OnMindRemoved(Entity<MartialKnowledgeComponent> ent, ref MindRemovedMessage args)
    {
        ent.Comp.MindDetached = true;
        RecomputeActive(ent, true);
    }

    private void OnMindAdded(Entity<MartialKnowledgeComponent> ent, ref MindAddedMessage args)
    {
        ent.Comp.MindDetached = false;
        RecomputeActive(ent, !_mobs.IsAlive(ent.Owner));
    }

    private void OnStateChanged(Entity<MartialKnowledgeComponent> ent, ref MobStateChangedEvent args)
    {
        RecomputeActive(ent, args.NewMobState != MobState.Alive);
    }

    internal bool TryGrant(EntityUid user, Entity<SunriseGrantMartialArtComponent> source, string? slot = null)
    {
        if (source.Comp.Recipient == user || TerminatingOrDeleted(source.Owner) || TerminatingOrDeleted(user)
            || !TryComp<MobStateComponent>(user, out var mobState) || mobState.CurrentState == MobState.Invalid)
            return false;

        Revoke(source);
        source.Comp.Recipient = user;
        // Запоминаем временный источник и при конфликте, чтобы он активировался после снятия конкурирующего.
        DoGrant(user, source.Comp.Style, source.Owner, slot, source.Comp.Restricted,
            source.Comp.Priority, source.Comp.ReplacePolicy);
        return true;
    }

    internal void Revoke(Entity<SunriseGrantMartialArtComponent> source)
    {
        if (source.Comp.Recipient is not { } user)
            return;

        source.Comp.Recipient = null;
        if (TerminatingOrDeleted(user) || !TryComp<MartialKnowledgeComponent>(user, out var knowledge))
            return;

        knowledge.Grants.RemoveAll(grant => grant.Source == source.Owner);
        RecomputeActive((user, knowledge), !_mobs.IsAlive(user));
    }

    internal bool CanGrant(EntityUid user, ProtoId<MartialArtPrototype> style, bool restricted,
        MartialUpgradePolicy upgradePolicy = MartialUpgradePolicy.UpgradeRestricted)
    {
        if (!TryComp<MartialKnowledgeComponent>(user, out var knowledge))
            return true;

        var group = _styles.ResolveSettings(style).Group;
        foreach (var grant in knowledge.Grants)
        {
            if (!_styles.TryGetArt(grant.Style, out _))
                continue;
            if (grant.Style == style)
            {
                if (grant.Source == null && (restricted || !grant.Restricted
                    || upgradePolicy == MartialUpgradePolicy.Reject))
                    return false;
            }
            else if (_styles.ResolveSettings(grant.Style).Group == group)
                return false;
        }
        return true;
    }

    internal void GrantPermanent(EntityUid user, ProtoId<MartialArtPrototype> style, bool restricted)
        => DoGrant(user, style, null, null, restricted, 0);

    private void DoGrant(EntityUid user, ProtoId<MartialArtPrototype> style, EntityUid? source,
        string? slot, bool restricted, int priority, MartialReplacePolicy replacePolicy = MartialReplacePolicy.Reject)
    {
        var knowledge = EnsureComp<MartialKnowledgeComponent>(user);
        if (source == null)
            knowledge.Grants.RemoveAll(grant => grant.Source == null && grant.Style == style);

        knowledge.Grants.Add(new(++_nextGrant, style, source, slot, restricted, priority, replacePolicy));
        RecomputeActive((user, knowledge), !_mobs.IsAlive(user));
    }

    private void RecomputeActive(Entity<MartialKnowledgeComponent> ent, bool unavailable)
    {
        var groups = new Dictionary<string, MartialGrant>();
        if (!unavailable && !ent.Comp.MindDetached)
        {
            foreach (var grant in ent.Comp.Grants.OrderBy(grant => grant.Id))
            {
                if (!_styles.TryGetArt(grant.Style, out _))
                    continue;

                var group = _styles.ResolveSettings(grant.Style).Group;
                if (!groups.TryGetValue(group, out _) || grant.ReplacePolicy == MartialReplacePolicy.Override)
                    groups[group] = grant;
            }
        }

        MartialGrant? best = null;
        foreach (var grant in groups.Values)
        {
            if (best == null || grant.Priority > best.Value.Priority ||
                grant.Priority == best.Value.Priority && grant.Id > best.Value.Id)
                best = grant;
        }

        // Полное знание той же школы сохраняется, даже если временный источник ограничен.
        var active = best?.Style;
        var restricted = best is { Restricted: true } && !ent.Comp.Grants.Exists(g => g.Style == active && !g.Restricted);
        if (active == ent.Comp.Active && restricted == ent.Comp.Restricted)
            return;

        var ev = new MartialKnowledgeChangedEvent(ent.Comp.Active, active, restricted);
        ent.Comp.Active = active;
        ent.Comp.Restricted = restricted;
        Dirty(ent);
        RaiseLocalEvent(ent.Owner, ref ev);
    }
}
