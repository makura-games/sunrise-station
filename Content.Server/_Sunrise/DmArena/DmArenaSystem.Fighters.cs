using System.Diagnostics.CodeAnalysis;
using Content.Server.EnergyDome;
using Content.Server.Ghost;
using Content.Server.Weapons.Ranged.Systems;
using Content.Shared._Sunrise.DmArena;
using Content.Shared.EnergyDome;
using Content.Shared.Examine;
using Content.Shared.Damage.Systems;
using Content.Shared.IdentityManagement;
using Content.Shared.Interaction.Events;
using Content.Shared.Inventory.Events;
using Content.Shared.Mind;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Popups;
using Content.Shared.Power;
using Content.Shared.Stunnable;
using Content.Shared.Throwing;
using Content.Shared.Weapons.Ranged.Components;
using Robust.Server.Audio;
using Robust.Shared.Audio;
using Robust.Shared.Containers;
using Robust.Shared.Enums;
using Robust.Shared.Player;

namespace Content.Server._Sunrise.DmArena;

public sealed partial class DmArenaSystem
{
    // Эта часть: бой, выбывание, выход и возврат в тело

    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private AudioSystem _audio = default!;
    [Dependency] private GunSystem _gun = default!;

    private static readonly SoundPathSpecifier LeaveSound = new("/Audio/Effects/pop_high.ogg");

    private bool TryGetFighterRule(
        Entity<DmArenaFighterComponent> fighter,
        [NotNullWhen(true)] out DmArenaRuleComponent? rule)
    {
        return _ruleQuery.TryComp(fighter.Comp.RuleEntity, out rule);
    }

    private bool IsIdleGhost(EntityUid uid)
    {
        return _ghostQuery.HasComp(uid) && !_fighterQuery.HasComp(uid);
    }

    [SubscribeNetworkEvent]
    private void OnExitChoice(DmArenaExitChoiceEvent ev, EntitySessionEventArgs args)
    {
        if (args.SenderSession.AttachedEntity is not { } ghost || !IsIdleGhost(ghost))
            return;

        if (ev.Stay)
            TryOpenLoadout(args.SenderSession);
        else
            TryLeaveToOriginalBody(ghost);
    }

    /// <summary>
    /// Возвращает свободного призрака в его тело и удаляет призрака.
    /// </summary>
    public bool TryLeaveToOriginalBody(EntityUid ghost)
    {
        if (!CanLeaveToOriginalBody(ghost, out var mindId, out var mind))
            return false;

        _mind.UnVisit(mindId, mind);
        QueueDel(ghost);
        return true;
    }

    /// <summary>
    /// Есть ли у призрака тело, в которое можно вернуться.
    /// </summary>
    public bool CanLeaveToOriginalBody(
        EntityUid ghost,
        out EntityUid mindId,
        [NotNullWhen(true)] out MindComponent? mind)
    {
        return _mind.TryGetMind(ghost, out mindId, out mind)
            && mind.OwnedEntity is { } body
            && body != ghost
            && Exists(body);
    }

    [SubscribeNetworkEvent]
    private void OnRevivalAccept(DmArenaRevivalAcceptEvent ev, EntitySessionEventArgs args)
    {
        if (args.SenderSession.AttachedEntity is { } current)
            TryReturnToBody(current);
    }

    /// <summary>
    /// Переносит бойца в прежнее живое тело и удаляет бойца.
    /// </summary>
    public bool TryReturnToBody(EntityUid current)
    {
        if (!CanReturnToBody(current, out var originalBody)
            || !TryComp<DmArenaFighterComponent>(current, out var fighter))
            return false;

        if (TryGetFighterRule((current, fighter), out var rule))
            rule.Players.Remove(current);

        _mindSwap.TryRestoreToOriginalBody(current);
        RemComp<DmArenaDormantBodyComponent>(originalBody);
        QueueDel(current);
        BroadcastStatus();
        return true;
    }

    /// <summary>
    /// Боец может вернуться, пока прежнее тело не мертво.
    /// </summary>
    public bool CanReturnToBody(EntityUid current, out EntityUid originalBody)
    {
        originalBody = default;

        if (!_fighterQuery.HasComp(current)
            || !TryComp<DmArenaMindSwapComponent>(current, out var swap)
            || !TryComp<MindComponent>(swap.OriginalMind, out var mind)
            || mind.OwnedEntity is not { } body
            || !TryComp<MobStateComponent>(body, out var mobState)
            || mobState.CurrentState == MobState.Dead)
            return false;

        originalBody = body;
        return true;
    }

    [SubscribeLocalEvent]
    private void OnFighterDamaged(Entity<DmArenaFighterComponent> ent, ref DamageDealtEvent args)
    {
        if (args.Damage.AnyPositive())
            MarkCombat(ent, args.Origin);
    }

    [SubscribeLocalEvent]
    private void OnDomeDamaged(Entity<EnergyDomeComponent> ent, ref DamageDealtEvent args)
    {
        if (args.Damage.AnyPositive()
            && ent.Comp.Generator is { } generator
            && TryComp<EnergyDomeGeneratorComponent>(generator, out var generatorComp)
            && generatorComp.DomeParentEntity is { } wearer
            && _fighterQuery.TryComp(wearer, out var fighter))
            MarkCombat((wearer, fighter), args.Origin);
    }

    private void MarkCombat(Entity<DmArenaFighterComponent> victim, EntityUid? origin)
    {
        if (origin is not { } attacker || attacker == victim.Owner || !_fighterQuery.TryComp(attacker, out var other))
            return;

        if (!_mobState.IsCritical(victim))
        {
            victim.Comp.LastAttacker = attacker;
            victim.Comp.LastCombat = _timing.CurTime;
        }

        if (!_mobState.IsCritical(attacker))
            other.LastCombat = _timing.CurTime;
    }

    [SubscribeLocalEvent]
    private void OnFighterThrownHit(Entity<DmArenaFighterComponent> ent, ref ThrowHitByEvent args)
    {
        ent.Comp.LastThrownHit = _timing.CurTime;
    }

    [SubscribeLocalEvent]
    private void OnFighterKnockDown(Entity<DmArenaFighterComponent> ent, ref KnockDownAttemptEvent args)
    {
        if (!args.Drop && ent.Comp.LastThrownHit == _timing.CurTime)
            args.Cancelled = true;
    }

    [SubscribeLocalEvent]
    private void OnFighterUnequip(Entity<DmArenaFighterComponent> ent, ref IsUnequippingTargetAttemptEvent args)
    {
        if (args.User == ent.Owner || !TryGetFighterRule(ent, out var rule) || (args.SlotFlags & rule.LockedSlots) == 0)
            return;

        args.Reason = "dm-arena-strip-locked";
        args.Cancel();
    }

    [SubscribeLocalEvent]
    private void OnFighterStateChanged(Entity<DmArenaFighterComponent> ent, ref MobStateChangedEvent args)
    {
        if (!TryGetFighterRule(ent, out var rule))
            return;

        if (args.NewMobState == MobState.Critical)
        {
            ent.Comp.LastCombat = TimeSpan.Zero;

            if (args.Origin is { } attacker && _fighterQuery.HasComp(attacker))
                ent.Comp.LastAttacker = attacker;
        }
        else if (args.NewMobState == MobState.Dead)
        {
            StartRespawnCooldown(ent, rule);
            RewardKill(ent, args.Origin);
            RemoveFromArena(ent, rule, false);
        }
    }

    [SubscribeLocalEvent]
    private void OnSuicideAttempt(Entity<DmArenaFighterComponent> ent, ref SuicideGhostEvent args)
    {
        if (args.Victim != ent.Owner || !TryGetFighterRule(ent, out var rule))
            return;

        // Без Handled в бою суицид не наносит урон
        args.Handled = TrySurrender(ent, rule);
    }

    [SubscribeLocalEvent]
    private void OnGhostAttempt(GhostAttemptHandleEvent args)
    {
        if (args.Mind.CurrentEntity is not { } entity
            || !_fighterQuery.TryComp(entity, out var fighter)
            || !TryGetFighterRule((entity, fighter), out var rule))
            return;

        args.Handled = true;
        args.Result = TrySurrender((entity, fighter), rule);
    }

    /// <summary>
    /// Выводит бойца с арены по его желанию. В бою отказывает и сообщает об этом.
    /// </summary>
    public bool TrySurrender(Entity<DmArenaFighterComponent> ent, DmArenaRuleComponent rule)
    {
        if (!CanSurrender(ent, rule))
        {
            _popup.PopupEntity(Loc.GetString("dm-arena-in-combat"), ent, ent);
            return false;
        }

        StartRespawnCooldown(ent, rule);
        RewardKill(ent);
        RemoveFromArena(ent, rule);
        return true;
    }

    /// <summary>
    /// Может ли боец уйти: вне боя, в крите или при отключённом запрете.
    /// </summary>
    public bool CanSurrender(Entity<DmArenaFighterComponent> ent, DmArenaRuleComponent rule)
    {
        return !DebugCombatLock
               || _mobState.IsCritical(ent)
               || _timing.CurTime >= ent.Comp.LastCombat + rule.CombatLock;
    }

    private void StartRespawnCooldown(EntityUid uid, DmArenaRuleComponent rule)
    {
        if (CompOrNull<ActorComponent>(uid)?.PlayerSession is { } session && !DebugNoCooldown.Contains(session.UserId))
            rule.RespawnCooldowns[session.UserId] = _timing.CurTime + rule.RespawnCooldown;
    }

    private void RemoveFromArena(Entity<DmArenaFighterComponent> ent, DmArenaRuleComponent rule, bool playSound = true)
    {
        var session = CompOrNull<ActorComponent>(ent)?.PlayerSession;

        if (playSound && _transform.TryGetMapOrGridCoordinates(ent, out var coords))
        {
            var name = Identity.Entity(ent, EntityManager);
            var message = Loc.GetString("dm-arena-leave", ("user", name));
            _popup.PopupCoordinates(message, coords.Value, PopupType.LargeCaution);
            _audio.PlayPvs(LeaveSound, coords.Value, AudioParams.Default.WithVolume(3));
        }

        ReleaseFighter(ent, rule);

        if (session?.AttachedEntity is { } ghost && _enabled)
            RaiseNetworkEvent(new DmArenaExitOfferEvent(CanLeaveToOriginalBody(ghost, out _, out _)), session);
    }

    private void LeaveArena(EntityUid uid)
    {
        if (_fighterQuery.TryComp(uid, out var fighter) && TryGetFighterRule((uid, fighter), out var rule))
            ReleaseFighter(uid, rule);
    }

    private void ReleaseFighter(EntityUid uid, DmArenaRuleComponent rule)
    {
        rule.Players.Remove(uid);
        rule.NeedsSweep = true;
        ClearOriginalBodyMarker(uid);
        _mindSwap.TryRestoreAsGhost(uid);
        QueueDel(uid);
        BroadcastStatus();
    }

    [SubscribeLocalEvent]
    private void OnFighterDetached(Entity<DmArenaFighterComponent> ent, ref PlayerDetachedEvent args)
    {
        if (args.Player.Status != SessionStatus.Disconnected)
            return;

        // Разум мог быть уже очищен, ищем по UserId
        var dormant = EntityQueryEnumerator<DmArenaDormantBodyComponent>();
        while (dormant.MoveNext(out var uid, out var marker))
        {
            if (marker.UserId != args.Player.UserId)
                continue;

            RemCompDeferred<DmArenaDormantBodyComponent>(uid);
            break;
        }

        if (!TryGetFighterRule(ent, out var rule))
            return;

        rule.Players.Remove(ent);
        rule.NeedsSweep = true;
        QueueDel(ent);
        BroadcastStatus();
    }

    [SubscribeLocalEvent]
    private void OnFighterTerminating(Entity<DmArenaFighterComponent> ent, ref EntityTerminatingEvent args)
    {
        if (!TryGetFighterRule(ent, out var rule) || !rule.Players.Remove(ent))
            return;

        rule.NeedsSweep = true;
        ClearOriginalBodyMarker(ent);
        _mindSwap.TryRestoreAsGhost(ent);
        BroadcastStatus();
    }

    private void ClearOriginalBodyMarker(EntityUid tempBody)
    {
        if (TryComp<DmArenaMindSwapComponent>(tempBody, out var swap)
            && TryComp<MindComponent>(swap.OriginalMind, out var mind)
            && mind.OwnedEntity is { } body)
            RemComp<DmArenaDormantBodyComponent>(body);
    }

    [SubscribeLocalEvent]
    private void OnOriginalBodyStateChanged(Entity<DmArenaDormantBodyComponent> ent, ref MobStateChangedEvent args)
    {
        if (args.NewMobState is MobState.Dead or MobState.Invalid || args.OldMobState == MobState.Alive)
            return;

        if (_player.TryGetSessionById(ent.Comp.UserId, out var session))
            RaiseNetworkEvent(new DmArenaRevivalOfferEvent(), session);
    }

    [SubscribeLocalEvent]
    private void OnOriginalBodyExamined(Entity<DmArenaDormantBodyComponent> ent, ref ExaminedEvent args)
    {
        if (!args.IsInDetailsRange)
            return;

        var key = _mobState.IsDead(ent) ? "comp-mind-examined-dead-and-ssd" : "comp-mind-examined-ssd";
        args.PushMarkup($"[color=yellow]{Loc.GetString(key, ("ent", ent.Owner))}[/color]");
    }

    private void RewardKill(Entity<DmArenaFighterComponent> victim, EntityUid? killer = null)
    {
        killer ??= victim.Comp.LastAttacker;

        if (_refillOnKill && killer is { } winner && _fighterQuery.HasComp(winner))
            RefillAmmo(winner);
    }

    private void RefillAmmo(EntityUid uid)
    {
        if (!TryComp<ContainerManagerComponent>(uid, out var manager))
            return;

        foreach (var container in _container.GetAllContainers(uid, manager))
        {
            // Патронник и барабан хранят уже потраченные патроны
            if (container.ID is "gun_chamber" or "revolver-ammo")
                continue;

            foreach (var contained in container.ContainedEntities)
            {
                RefillAmmo(contained);
                RefillProviders(contained);
            }
        }
    }

    private void RefillProviders(EntityUid uid)
    {
        if (TryComp<BallisticAmmoProviderComponent>(uid, out var ballistic))
            _gun.RefillBallisticAmmo((uid, ballistic));

        if (TryComp<RevolverAmmoProviderComponent>(uid, out var revolver))
            _gun.RefillRevolver((uid, revolver));

        if (!HasComp<BatteryAmmoProviderComponent>(uid))
            return;

        var getCharge = new GetChargeEvent();
        RaiseLocalEvent(uid, ref getCharge);

        var missing = getCharge.MaxCharge - getCharge.CurrentCharge;
        if (getCharge.MaxCharge <= 0 || missing <= 0)
            return;

        var change = new ChangeChargeEvent(missing);
        RaiseLocalEvent(uid, ref change);
    }
}
