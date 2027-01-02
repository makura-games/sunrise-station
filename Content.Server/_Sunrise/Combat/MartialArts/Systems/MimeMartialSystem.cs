using Content.Server._Sunrise.Combat.MartialArts.Components;
using Content.Shared._Sunrise.Combat.MartialArts.Components;
using Content.Shared._Sunrise.Combat.MartialArts.Events;
using Content.Shared._Sunrise.Combat.MartialArts.Prototypes;
using Content.Shared._Sunrise.Combat.MartialArts.Systems;
using Content.Shared.Abilities.Mime;
using Content.Shared.Actions;
using Content.Shared.Hands;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._Sunrise.Combat.MartialArts.Systems;

public sealed partial class MimeMartialSystem : EntitySystem
{
    [Dependency] private SharedMartialPrototypeSystem _styles = default!;
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private IGameTiming _timing = default!;

    private static readonly EntProtoId StunnerAction = "SunriseActionMimeStunner";
    private static readonly EntProtoId Stunner = "SunriseMimeStunner";
    private static readonly EntProtoId EliteManual = "SunriseManualMimeElite";
    private static readonly TimeSpan Recharge = TimeSpan.FromSeconds(30);

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<SunriseTeachMartialArtComponent, InteractUsingEvent>(OnCombine);
        SubscribeLocalEvent<MartialKnowledgeComponent, MartialKnowledgeChangedEvent>(OnStyleChanged);
        SubscribeLocalEvent<SunriseMimeStunnerUserComponent, SunriseMimeStunnerActionEvent>(OnSummon);
        SubscribeLocalEvent<SunriseMimeStunnerComponent, GotUnequippedHandEvent>(OnUnequipped);
        SubscribeLocalEvent<SunriseMimeStunnerComponent, ComponentShutdown>(OnWeaponShutdown);
    }

    private void OnCombine(Entity<SunriseTeachMartialArtComponent> book, ref InteractUsingEvent args)
    {
        if (!args.Handled && TryCombine(book, args.User, args.Used))
            args.Handled = true;
    }

    private void OnStyleChanged(Entity<MartialKnowledgeComponent> ent, ref MartialKnowledgeChangedEvent args)
    {
        if (_styles.HasAbility(ent, MartialAbility.MimeStunner))
        {
            var state = EnsureComp<SunriseMimeStunnerUserComponent>(ent);
            _actions.AddAction(ent, ref state.Action, StunnerAction);
            if (state.ReadyAt > _timing.CurTime)
                _actions.SetCooldown(state.Action, state.ReadyAt - Recharge, state.ReadyAt);
            return;
        }

        if (!TryComp<SunriseMimeStunnerUserComponent>(ent, out var previous))
            return;

        _actions.RemoveAction(ent.Owner, previous.Action);
        previous.Action = null;
        if (previous.Weapon is { } weapon)
            QueueDel(weapon);
    }

    private void OnSummon(Entity<SunriseMimeStunnerUserComponent> ent, ref SunriseMimeStunnerActionEvent args)
    {
        if (!args.Handled && args.Action.Owner == ent.Comp.Action && TrySummon(ent))
            args.Handled = true;
    }

    private void OnUnequipped(Entity<SunriseMimeStunnerComponent> ent, ref GotUnequippedHandEvent args)
    {
        BeginRecharge(ent);
        QueueDel(ent);
    }

    private void OnWeaponShutdown(Entity<SunriseMimeStunnerComponent> ent, ref ComponentShutdown args)
        => BeginRecharge(ent);

    private bool TryCombine(Entity<SunriseTeachMartialArtComponent> book, EntityUid user, EntityUid used)
    {
        if (!CanCombine(book, user, used))
            return false;

        QueueDel(book);
        QueueDel(used);
        SpawnAtPosition(EliteManual, Transform(user).Coordinates);
        return true;
    }

    private bool CanCombine(Entity<SunriseTeachMartialArtComponent> book, EntityUid user, EntityUid used)
    {
        if (book.Comp.Uses <= 0 || EntityManager.IsQueuedForDeletion(book) || EntityManager.IsQueuedForDeletion(used)
            || !TryComp<SunriseTeachMartialArtComponent>(used, out var other) || other.Uses <= 0
            || !_hands.IsHolding(user, used, out _))
            return false;

        return (book.Comp.Style.Id, other.Style.Id) is ("SunriseMimeStunner", "SunriseMimeWall")
            or ("SunriseMimeWall", "SunriseMimeStunner");
    }

    private bool TrySummon(Entity<SunriseMimeStunnerUserComponent> ent)
    {
        if (!CanSummon(ent))
            return false;

        var weapon = SpawnAtPosition(Stunner, Transform(ent).Coordinates);
        if (!_hands.TryPickupAnyHand(ent.Owner, weapon))
        {
            QueueDel(weapon);
            return false;
        }

        Comp<SunriseMimeStunnerComponent>(weapon).Summoner = ent.Owner;
        ent.Comp.Weapon = weapon;
        _actions.SetEnabled(ent.Comp.Action, false);
        return true;
    }

    private bool CanSummon(Entity<SunriseMimeStunnerUserComponent> ent)
        => ent.Comp.Weapon == null && ent.Comp.ReadyAt <= _timing.CurTime
            && _styles.HasAbility(ent, MartialAbility.MimeStunner)
            && TryComp<MimePowersComponent>(ent, out var mime) && mime.Enabled
            && _hands.TryGetEmptyHand(ent.Owner, out _);

    private void BeginRecharge(Entity<SunriseMimeStunnerComponent> ent)
    {
        if (ent.Comp.Summoner is not { } user || TerminatingOrDeleted(user)
            || !TryComp<SunriseMimeStunnerUserComponent>(user, out var state) || state.Weapon != ent.Owner)
            return;

        state.Weapon = null;
        state.ReadyAt = _timing.CurTime + Recharge;
        if (state.Action is { } action)
        {
            _actions.SetEnabled(action, true);
            _actions.SetCooldown(action, Recharge);
        }
    }
}
