using Content.Shared._Sunrise.Silicons;
using Content.Shared.Emag.Systems;
using Content.Shared.Interaction;
using Content.Shared.Radio;
using Content.Shared.Mobs;
using Content.Shared.Mind.Components;
using Content.Server._Sunrise.Silicons.Laws.Components;
using Content.Server.Silicons.Laws;
using Content.Shared.Silicons.Laws.Components;
using Content.Shared.StationAi;
using Content.Shared.Verbs;
using Robust.Shared.Timing;
using System.Numerics;
using Content.Server.Station.Systems;
using Content.Shared.Mobs.Systems;
using Content.Shared.NPC.Systems;
using Content.Shared.Silicons.Borgs.Components;
using Content.Shared.Silicons.StationAi;
using Robust.Shared.Prototypes;
using Content.Shared.NPC.Prototypes;

namespace Content.Server._Sunrise.Silicons;

/// <summary>Назначает станционным боргам постоянного родителя без изменения их физических координат.</summary>
public sealed partial class StationAiBorgParentSystem : EntitySystem
{
    [Dependency] private StationSystem _station = default!;
    [Dependency] private SharedStationAiSystem _ai = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private MobStateSystem _mob = default!;
    [Dependency] private NpcFactionSystem _faction = default!;

    private static readonly ProtoId<NpcFactionPrototype> Crew = "NanoTrasen";
    private static readonly ProtoId<RadioChannelPrototype> BinaryChannel = "Binary";
    [Dependency] private SiliconLawSystem _laws = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private EmagSystem _emag = default!;
    private readonly Dictionary<EntityUid, int> _loadsBuffer = new();
    private TimeSpan _nextCheck;
    private bool _refresh;

    public override void Initialize()
    {
        base.Initialize();
        InitializeGallery();
        SubscribeLocalEvent<BorgChassisComponent, GetVerbsEvent<AlternativeVerb>>(OnSelectParent);
        SubscribeLocalEvent<BorgTransponderComponent, MobStateChangedEvent>(OnBorgState);
        SubscribeLocalEvent<BorgTransponderComponent, MindAddedMessage>(OnBorgMind);
        SubscribeLocalEvent<BorgTransponderComponent, MapInitEvent>(OnBorgInit);
        SubscribeLocalEvent<BorgTransponderComponent, ComponentShutdown>(OnBorgShutdown);
        SubscribeLocalEvent<StationAiHeldComponent, MapInitEvent>(OnAiInit);
        InitializeReset();
    }

    private void OnBorgInit(Entity<BorgTransponderComponent> ent, ref MapInitEvent args)
    {
        _refresh = true;
    }
    private void OnAiInit(Entity<StationAiHeldComponent> ent, ref MapInitEvent args) => _refresh = true;

    private void OnBorgMind(Entity<BorgTransponderComponent> ent, ref MindAddedMessage args)
    {
        if (TryComp<BorgAiParentComponent>(ent, out var link))
            link.WasConnected = false;
        _refresh = true;
    }

    private void OnBorgState(Entity<BorgTransponderComponent> ent, ref MobStateChangedEvent args)
    {
        if (TryComp<StationAiVisionComponent>(ent, out var camera))
            _ai.SetVisionEnabled((ent.Owner, camera), args.NewMobState == MobState.Alive && CameraPowered(ent.Owner, ent.Comp));
    }

    private void OnBorgShutdown(Entity<BorgTransponderComponent> ent, ref ComponentShutdown args)
    {
        if (TerminatingOrDeleted(ent))
            return;

        RemCompDeferred<BorgAiParentComponent>(ent);
        UpdateAlbum(ent.Owner, disconnected: true);
        RemCompDeferred<BorgLockdownComponent>(ent);

        if (TryComp<StationAiVisionComponent>(ent, out var camera))
            _ai.SetVisionEnabled((ent.Owner, camera), false);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        if (!_refresh && _timing.CurTime < _nextCheck)
            return;

        _refresh = false;
        _nextCheck = _timing.CurTime + TimeSpan.FromSeconds(1);
        var query = EntityQueryEnumerator<BorgChassisComponent, BorgTransponderComponent>();
        while (query.MoveNext(out var uid, out _, out var transmitter))
        {
            if (TryComp<StationAiVisionComponent>(uid, out var camera))
                _ai.SetVisionEnabled((uid, camera), _mob.IsAlive(uid) && CameraPowered(uid, transmitter));

            var parent = ResolveParent(uid, out var assigned);
            ReleaseLostLock(uid, parent);
            _laws.RefreshBorgLaws(uid);

            if (!TryComp<BorgAiParentComponent>(uid, out var link))
                continue;

            if (parent == null)
            {
                if (link.WasConnected)
                {
                    Notify(uid, "station-ai-link-lost", uid);
                    UpdateAlbum(uid);
                }

                link.WasConnected = false;
                continue;
            }

            if (!assigned)
                Synchronize(uid, parent.Value, link);
        }
    }

    public bool SameStation(EntityUid core, EntityUid target)
    {
        var station = _station.GetOwningStation(core);
        return _station.GetOwningStation(target) == station &&
               (station != null || Transform(core).MapID == Transform(target).MapID);
    }

    /// <summary>
    /// Сохраняем связь, при первом выборе учитываем нагрузку, затем расстояние. Для равноудалённых
    /// ядер порядок определяется идентификатором ИИ.
    /// </summary>
    public EntityUid? ResolveParent(EntityUid borg) => ResolveParent(borg, out _);

    private EntityUid? ResolveParent(EntityUid borg, out bool assigned)
    {
        assigned = false;
        if (!HasComp<BorgChassisComponent>(borg) || !HasComp<BorgTransponderComponent>(borg) ||
            TerminatingOrDeleted(borg) || !_faction.IsMember(borg, Crew))
            return null;

        if (TryComp<BorgAiParentComponent>(borg, out var link) && !TerminatingOrDeleted(link.Parent))
        {
            if (IsAiLinkBlocked(link.Parent) || !_ai.TryGetCore(link.Parent, out var core))
                return null;

            if (SameStation(core.Owner, borg))
                return _mob.IsDead(link.Parent) ? null : link.Parent;
        }

        _loadsBuffer.Clear();
        var links = EntityQueryEnumerator<BorgAiParentComponent, BorgTransponderComponent>();
        while (links.MoveNext(out var other, out var existing, out _))
        {
            if (other != borg && IsLinked(other, existing.Parent))
                _loadsBuffer[existing.Parent] = _loadsBuffer.GetValueOrDefault(existing.Parent) + 1;
        }

        var minimum = int.MaxValue;
        EntityUid? closest = null;
        var distance = float.PositiveInfinity;
        var position = _transform.GetWorldPosition(borg);
        var query = EntityQueryEnumerator<StationAiCoreComponent>();
        while (query.MoveNext(out var uid, out var aiCore))
        {
            if (!SameStation(uid, borg) || !_ai.TryGetHeld((uid, aiCore), out var brain) ||
                TerminatingOrDeleted(brain.Value) || _mob.IsDead(brain.Value) || IsAiLinkBlocked(brain.Value))
                continue;

            var current = Transform(uid).MapID == Transform(borg).MapID
                ? Vector2.DistanceSquared(position, _transform.GetWorldPosition(uid))
                : float.PositiveInfinity;
            var load = _loadsBuffer.GetValueOrDefault(brain.Value);
            if (load > minimum || load == minimum && closest != null && (current > distance ||
                current.Equals(distance) && brain.Value.CompareTo(closest.Value) >= 0))
                continue;

            minimum = load;
            closest = brain;
            distance = current;
        }

        if (closest is { } parent)
        {
            Bind(borg, parent);
            assigned = true;
        }

        return closest;
    }

    public bool TryGetBoundParent(EntityUid borg, out EntityUid parent)
    {
        parent = default;
        if (!HasComp<BorgChassisComponent>(borg) || !HasComp<BorgTransponderComponent>(borg) ||
            TerminatingOrDeleted(borg) || !TryComp<BorgAiParentComponent>(borg, out var link) ||
            TerminatingOrDeleted(link.Parent) || _mob.IsDead(link.Parent) ||
            !_ai.TryGetCore(link.Parent, out var core) || !SameStation(core.Owner, borg))
            return false;

        parent = link.Parent;

        return true;
    }

    private bool IsAiLinkBlocked(EntityUid uid)
    {
        var ev = new BorgAiLinkBlockedEvent();
        RaiseLocalEvent(uid, ref ev);

        return ev.Blocked;
    }

    public bool IsLinked(EntityUid borg, EntityUid brain) =>
        _faction.IsMember(borg, Crew) && !IsAiLinkBlocked(brain) &&
        HasComp<BorgTransponderComponent>(borg) && TryComp<BorgAiParentComponent>(borg, out var link) &&
        link.Parent == brain && !TerminatingOrDeleted(brain) && !_mob.IsDead(brain) && _ai.TryGetCore(brain, out var core) && SameStation(core.Owner, borg);

    private void ReleaseLostLock(EntityUid borg, EntityUid? parent)
    {
        if (TryComp<BorgTransponderComponent>(borg, out var transmitter) && transmitter.FakeLocked && parent == null)
            _borg.SetFakeLocked((borg, transmitter), false);

        if (!TryComp<BorgLockdownComponent>(borg, out var lockdown) ||
            lockdown.LockingAi is not { } owner || owner == parent)
            return;

        RemComp<BorgLockdownComponent>(borg);
        Notify(borg, "station-ai-link-unlock", borg);
    }

    private void Bind(EntityUid borg, EntityUid parent)
    {
        ReleaseLostLock(borg, parent);
        var link = EnsureComp<BorgAiParentComponent>(borg);
        link.Parent = parent;
        link.WasConnected = false;
        Synchronize(borg, parent, link);
    }

    private void Synchronize(EntityUid borg, EntityUid brain, BorgAiParentComponent link)
    {
        var model = Comp<BorgTransponderComponent>(borg).Name;
        var module = Comp<BorgChassisComponent>(borg).SelectedModule;
        if (!link.WasConnected)
        {
            Notify(brain, "station-ai-link-new", borg);
            Notify(borg, "station-ai-link-master", brain);
            SyncPhotos(borg, brain);
            UpdateAlbum(borg);
        }
        else
        {
            if (link.LastName != Name(borg))
                Notify(brain, "station-ai-link-rename", borg, link.LastName ?? string.Empty);
            if (model != link.LastModel || module != link.LastModule)
                Notify(brain, "station-ai-link-module", borg, module is { } id && Exists(id) ? Name(id) : model);
        }

        link.WasConnected = true;
        link.LastName = Name(borg);
        link.LastModel = model;
        link.LastModule = module;

        if (IsAiLinkBlocked(brain) || HasComp<BlockLawChangeComponent>(borg) ||
            IsAiLinkBlocked(borg) || _mob.IsDead(borg) ||
            !TryComp<SiliconLawProviderComponent>(borg, out var provider) || provider.Subverted ||
            !HasComp<SiliconLawBoundComponent>(brain) || !HasComp<SiliconLawBoundComponent>(borg))
            return;

        var source = _laws.GetLaws(brain);
        var current = _laws.GetLaws(borg);
        if (current.ObeysTo == source.ObeysTo && source.Laws.Count == current.Laws.Count)
        {
            var same = true;
            for (var i = 0; i < source.Laws.Count; i++)
            {
                if (source.Laws[i].Equals(current.Laws[i]) && source.Laws[i].Corrupted == current.Laws[i].Corrupted)
                    continue;

                same = false;
                break;
            }

            if (same)
                return;
        }

        _laws.AssignBorgLaws((borg, provider), source);
    }

    private void OnSelectParent(Entity<BorgChassisComponent> ent, ref GetVerbsEvent<AlternativeVerb> args)
    {
        AddResetBorgVerb(ent, ref args);

        if (!args.CanAccess || !args.CanInteract || ent.Comp.BrainEntity != null || !HasComp<BorgTransponderComponent>(ent))
            return;

        var user = args.User;
        var query = EntityQueryEnumerator<StationAiCoreComponent>();
        while (query.MoveNext(out var core, out var comp))
        {
            if (!_ai.TryGetHeld((core, comp), out var brain) || !CanAssign(ent.AsNullable(), brain.Value, user))
                continue;

            var target = brain.Value;
            args.Verbs.Add(new AlternativeVerb
            {
                Text = Loc.GetString("station-ai-link-assign", ("name", Name(target))),
                Act = () => TryAssign(ent.AsNullable(), target, user),
            });
        }
    }

    public bool CanAssign(Entity<BorgChassisComponent?> borg, EntityUid brain, EntityUid user, bool quiet = false)
    {
        return !TerminatingOrDeleted(borg.Owner) && !TerminatingOrDeleted(brain) && !TerminatingOrDeleted(user) &&
               Resolve(borg, ref borg.Comp, false) && borg.Comp.BrainEntity == null &&
               HasComp<BorgTransponderComponent>(borg) && _faction.IsMember(borg.Owner, Crew) &&
               !HasComp<BlockLawChangeComponent>(borg) && !IsAiLinkBlocked(brain) &&
               !_mob.IsDead(brain) && _ai.TryGetCore(brain, out var core) && SameStation(core.Owner, borg) &&
               !IsLinked(borg, brain) && _interaction.InRangeUnobstructed(user, borg.Owner);
    }

    public bool TryAssign(Entity<BorgChassisComponent?> borg, EntityUid brain, EntityUid user)
    {
        if (!CanAssign(borg, brain, user))
            return false;

        Bind(borg, brain);
        Notify(user, "station-ai-link-assigned", brain);

        return true;
    }

    public bool ShouldHighlightMessage(ProtoId<RadioChannelPrototype> channel, EntityUid receiver, EntityUid sender)
    {
        return channel == BinaryChannel && SameNetwork(receiver, sender);
    }

    public bool SameNetwork(EntityUid receiver, EntityUid sender)
    {
        if (receiver == sender || _emag.CheckFlag(receiver, EmagType.Interaction))
            return false;

        var brain = TryComp<BorgAiParentComponent>(receiver, out var link) ? link.Parent : receiver;
        return (brain == receiver || IsLinked(receiver, brain)) && (brain == sender || IsLinked(sender, brain));
    }
}

[ByRefEvent]
public record struct BorgAiLinkBlockedEvent(bool Blocked = false);
