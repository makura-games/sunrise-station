using System.Numerics;
using Content.Shared._Sunrise.Movement.Carrying;
using Content.Shared.ActionBlocker;
using Content.Shared.Administration.Logs;
using Content.Shared.Alert;
using Content.Shared.CombatMode;
using Content.Shared.Cuffs;
using Content.Shared.Cuffs.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.Database;
using Content.Shared.Effects;
using Content.Shared.Hands;
using Content.Shared.Hands.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Inventory.VirtualItem;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Events;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Movement.Pulling.Events;
using Content.Shared.Movement.Pulling.Systems;
using Content.Shared.Movement.Systems;
using Content.Shared.Popups;
using Content.Shared.Pulling.Events;
using Content.Shared.Random.Helpers;
using Content.Shared.Speech;
using Content.Shared.Standing;
using Content.Shared.Throwing;
using Content.Shared.Weapons.Melee;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Wieldable.Components;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Input.Binding;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Shared._Sunrise.Combat;

public sealed partial class SharedGrabSystem : EntitySystem
{
    [Dependency] private PullingSystem _pull = default!;
    [Dependency] private ISharedAdminLogManager _adminLogger = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedVirtualItemSystem _virtual = default!;
    [Dependency] private SharedCombatModeSystem _combat = default!;
    [Dependency] private SharedCombatContestSystem _contest = default!;
    [Dependency] private SharedStaminaSystem _stamina = default!;
    [Dependency] private MobStateSystem _mob = default!;
    [Dependency] private ActionBlockerSystem _blocker = default!;
    [Dependency] private StandingStateSystem _standing = default!;
    [Dependency] private MovementSpeedModifierSystem _speed = default!;
    [Dependency] private ThrowingSystem _throwing = default!;
    [Dependency] private AlertsSystem _alerts = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedColorFlashEffectSystem _flash = default!;
    [Dependency] private INetManager _net = default!;
    [Dependency] private IGameTiming _timing = default!;

    private const string Holding = "SunriseHolding";
    private const string Held = "SunriseHeld";
    private static readonly ProtoId<AlertPrototype> MeleeGrabDefenseAlert = "SunriseMeleeHandsFull";
    private const float GrabThrowDistance = 4f;
    private const float GrabThrowSpeed = 7f;
    private static readonly SoundPathSpecifier GrabSound = new("/Audio/Effects/thudswoosh.ogg");

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<PullerComponent, SunriseGrabInputEvent>(OnGrab);
        SubscribeLocalEvent<PullerComponent, CombatModeChangedEvent>(OnMode);
        SubscribeLocalEvent<PullerComponent, ComponentShutdown>(OnPullerShutdown);
        SubscribeLocalEvent<PullerComponent, BeforeThrowEvent>(OnThrow);
        SubscribeLocalEvent<PullerComponent, StartCarryAttemptEvent>(OnCarry);
        SubscribeLocalEvent<SunriseGrabbedComponent, StartBeingCarryAttemptEvent>(OnCarried);
        SubscribeLocalEvent<SunriseGrabbedComponent, BeingPulledAttemptEvent>(OnTakeover);
        SubscribeLocalEvent<ThrownItemComponent, BeingPulledAttemptEvent>(OnThrownPullAttempt);
        SubscribeLocalEvent<SunriseGrabbedComponent, UpdateCanMoveEvent>(OnMove);
        SubscribeLocalEvent<SunriseGrabbedComponent, MoveInputEvent>(OnMoveInput, after: [typeof(PullingSystem)]);
        SubscribeLocalEvent<SunriseGrabbedComponent, SpeakAttemptEvent>(OnSpeak);
        SubscribeLocalEvent<SunriseGrabbedComponent, AttemptStopPullingEvent>(OnStopAttempt,
            [typeof(PullingSystem)], [typeof(SharedCuffableSystem)]);
        SubscribeLocalEvent<SunriseGrabbedComponent, PullStoppedMessage>(OnStopped);
        SubscribeLocalEvent<HandsComponent, SunriseGrabDefenseHandChangedEvent>(OnMeleeDefenseHandChanged);
        CommandBinds.Builder
            .Bind(SunriseCombatKeys.ResistGrab, InputCmdHandler.FromDelegate(OnResist, handle: false))
            .Register<SharedGrabSystem>();
    }

    public override void Shutdown()
    {
        CommandBinds.Unregister<SharedGrabSystem>();
        base.Shutdown();
    }

    public static void ApplyGrabSpeed(SunriseGrabbedComponent grab, RefreshMovementSpeedModifiersEvent args)
    {
        var factor = grab.Stage switch
        {
            SunriseGrabStage.Hard => 0.7f,
            SunriseGrabStage.Suffocate => 0.4f,
            _ => 1f,
        };
        args.ModifySpeed(factor, factor);
    }

    private void OnGrab(Entity<PullerComponent> ent, ref SunriseGrabInputEvent args)
    {
        if (!_combat.IsInCombatMode(ent.Owner) || !HasComp<MobStateComponent>(args.Target) || !ent.Comp.NeedsHands)
            return;

        if (HasComp<SunriseGrabbedComponent>(args.Target))
        {
            args.Handled = true;
            if (_net.IsServer)
                TryGrab(ent, args.Target);
            return;
        }

        args.Handled = true;
        if (_net.IsServer)
            TryGrab(ent, args.Target);
    }

    private void OnMode(Entity<PullerComponent> ent, ref CombatModeChangedEvent args)
    {
        if (!args.IsInCombatMode)
            TryReleaseGrab(ent);
    }

    private void OnPullerShutdown(Entity<PullerComponent> ent, ref ComponentShutdown args)
    {
        if (!TerminatingOrDeleted(ent.Owner))
            TryReleaseGrab(ent);
    }

    private void TryReleaseGrab(Entity<PullerComponent> ent)
    {
        if (_net.IsServer && ent.Comp.Pulling is { } target && HasComp<SunriseGrabbedComponent>(target)
            && TryComp<PullableComponent>(target, out var pulled) && pulled.Puller == ent.Owner)
            _pull.TryStopPull(target, pulled, ent.Owner);
    }

    private void OnCarry(Entity<PullerComponent> ent, ref StartCarryAttemptEvent args)
    {
        if (HasComp<SunriseGrabbedComponent>(ent.Comp.Pulling) || HasComp<SunriseGrabbedComponent>(ent))
            args.Cancelled = true;
    }

    private void OnCarried(Entity<SunriseGrabbedComponent> ent, ref StartBeingCarryAttemptEvent args)
    {
        args.Cancelled = true;
    }

    private void OnTakeover(Entity<SunriseGrabbedComponent> ent, ref BeingPulledAttemptEvent args)
    {
        args.Cancel();
    }

    private void OnThrownPullAttempt(Entity<ThrownItemComponent> ent, ref BeingPulledAttemptEvent args)
    {
        if (ent.Comp.SunriseCombatImpact)
            args.Cancel();
    }

    private void OnMove(Entity<SunriseGrabbedComponent> ent, ref UpdateCanMoveEvent args)
    {
        args.Cancel();
    }

    private void OnSpeak(Entity<SunriseGrabbedComponent> ent, ref SpeakAttemptEvent args)
    {
        if (ent.Comp.Stage == SunriseGrabStage.Suffocate)
            args.Cancel();
    }

    private void OnMoveInput(Entity<SunriseGrabbedComponent> ent, ref MoveInputEvent args)
    {
        if (ent.Comp.Stage == SunriseGrabStage.Soft && args.HasDirectionalMovement)
            TryResist(ent.Owner);
    }

    private void OnResist(ICommonSession? session)
    {
        if (session?.AttachedEntity is { } uid)
            TryResist(uid);
    }

    private void OnEscape(Entity<SunriseGrabbedComponent> ent, ref AttemptStopPullingEvent args)
    {
        if (args.Cancelled || args.User != ent.Owner)
            return;

        if (!CanEscape(ent, out var holder))
        {
            args.Cancelled = true;
            return;
        }

        if (!TryEscape(ent, holder))
        {
            args.Cancelled = true;
            return;
        }

        if (_net.IsClient)
        {
            // Очистку захвата подтверждает сервер.
            args.Cancelled = true;
        }
    }

    private void OnStopAttempt(Entity<SunriseGrabbedComponent> ent, ref AttemptStopPullingEvent args)
    {
        if (args.User == ent.Owner && _mob.IsIncapacitated(ent.Owner))
        {
            args.Cancelled = true;
            return;
        }

        OnEscape(ent, ref args);
    }

    private void OnStopped(Entity<SunriseGrabbedComponent> ent, ref PullStoppedMessage args)
    {
        if (_net.IsClient || args.PulledUid != ent.Owner)
            return;

        _alerts.ClearAlert(args.PullerUid, Holding);
        _alerts.ClearAlert(ent.Owner, Held);
        RemComp<SunriseGrabbedComponent>(ent);
        foreach (var hand in new List<EntityUid>(_hands.EnumerateHeld(args.PullerUid)))
        {
            if (!TryComp<VirtualItemComponent>(hand, out var item) || item.BlockingEntity != ent.Owner)
                continue;
            if (!_hands.TryDrop(args.PullerUid, hand, checkActionBlocker: false))
                _virtual.DeleteVirtualItem((hand, item), args.PullerUid);
        }

        _blocker.UpdateCanMove(ent.Owner);
        _speed.RefreshMovementSpeedModifiers(args.PullerUid);
    }

    private void OnThrow(Entity<PullerComponent> ent, ref BeforeThrowEvent args)
    {
        if (args.Cancelled || ent.Comp.Pulling is not { } target
            || !TryComp<SunriseGrabbedComponent>(target, out var grab)
            || !TryComp<VirtualItemComponent>(args.ItemUid, out var item) || item.BlockingEntity != target)
            return;

        args.Cancelled = true;
        if (_net.IsServer)
            TryThrow(ent.Owner, target, grab.Stage, args.Direction);
    }

    private void TryThrow(EntityUid user, EntityUid target, SunriseGrabStage stage, Vector2 direction)
    {
        if (!CanThrow(user, target, stage, direction, out var pulled))
            return;

        if (!_pull.TryStopPull(target, pulled, user))
            return;

        DoThrow(user, target, direction);
    }

    private bool CanThrow(EntityUid user, EntityUid target, SunriseGrabStage stage, Vector2 direction, out PullableComponent pulled)
    {
        pulled = default!;
        if (stage >= SunriseGrabStage.Hard && _combat.IsInCombatMode(user) && direction.LengthSquared() >= 0.0001f
            && _blocker.CanAttack(user, target) && TryComp<PullableComponent>(target, out var targetPullable)
            && targetPullable is not null && targetPullable.Puller == user)
        {
            pulled = targetPullable;
            return true;
        }

        return false;
    }

    private void DoThrow(EntityUid user, EntityUid target, Vector2 direction)
    {
        // Сохраняем полную скорость в полёте. После приземления тело тормозит о пол.
        var length = MathF.Min(direction.Length(), GrabThrowDistance);
        if (_throwing.TryThrow(target, direction.Normalized() * length, GrabThrowSpeed, user, pushbackRatio: 0f,
                compensateFriction: false, doSpin: false) && TryComp<ThrownItemComponent>(target, out var thrown))
        {
            thrown.SunriseCombatImpact = true;
            thrown.SunriseGrabContacts = [];
        }
    }

    private bool CanEscape(Entity<SunriseGrabbedComponent> ent, out EntityUid holder)
    {
        holder = default;
        if (_timing.CurTime < ent.Comp.NextEscape || !_blocker.CanInteract(ent.Owner, null)
            || !TryComp<PullableComponent>(ent, out var pulled) || pulled.Puller is not { } currentHolder)
            return false;

        holder = currentHolder;
        return true;
    }

    private bool TryEscape(Entity<SunriseGrabbedComponent> ent, EntityUid holder)
    {
        if (ent.Comp.Stage == SunriseGrabStage.Soft || ent.Comp.Failures >= 5)
            return true;

        var chance = ent.Comp.Stage == SunriseGrabStage.Hard ? 0.4f : 0.25f;
        if (_standing.IsDown(ent.Owner))
            chance *= 0.75f;

        chance = chance / _contest.Advantage(holder, ent.Owner) + 0.1f * ent.Comp.Failures;
        if (SharedRandomExtensions.PredictedProb(_timing, Math.Clamp(chance, 0.1f, 0.95f),
                GetNetEntity(ent), GetNetEntity(holder)))
            return true;

        ent.Comp.Failures++;
        ent.Comp.NextEscape = _timing.CurTime + TimeSpan.FromSeconds(2);
        Dirty(ent);
        if (_net.IsServer)
        {
            ShowHeld(ent);
            _popup.PopupEntity(Loc.GetString("sunrise-grab-failed"), ent.Owner, ent.Owner);
        }

        return false;
    }

    private bool CanResist(EntityUid uid)
    {
        return HasComp<SunriseGrabbedComponent>(uid) && TryComp<PullableComponent>(uid, out var pulled)
               && pulled.Puller != null;
    }

    private void TryResist(EntityUid uid)
    {
        if (!_net.IsServer || !CanResist(uid))
            return;

        DoResist(uid);
    }

    private void DoResist(EntityUid uid)
    {
        if (TryComp<PullableComponent>(uid, out var pulled))
            _pull.TryStopPull(uid, pulled, uid);
    }

    private void TryGrab(Entity<PullerComponent> ent, EntityUid target)
    {
        if (!TryComp<MeleeWeaponComponent>(ent, out var melee) || !CanGrab(ent, target, melee))
            return;

        if (_hands.TryGetActiveItem(ent.Owner, out var active) && HasComp<HandcuffComponent>(active))
        {
            _popup.PopupEntity(Loc.GetString("sunrise-grab-cuffs"), ent.Owner, ent.Owner);
            return;
        }

        if (ent.Comp.Pulling != target && !_pull.TryStartPull(ent.Owner, target))
            return;

        if (ent.Comp.Pulling != target || !TryComp<PullableComponent>(target, out var pulled)
            || pulled.Puller != ent.Owner)
            return;

        DoGrab(ent, target, pulled, melee);
    }

    private bool CanGrab(Entity<PullerComponent> ent, EntityUid target, MeleeWeaponComponent melee)
    {
        return ent.Owner != target && _timing.CurTime >= melee.NextAttack && _mob.IsAlive(ent.Owner)
            && HasComp<MobStateComponent>(target) && HasComp<HandsComponent>(ent)
            && !HasComp<ActiveCarrierComponent>(ent) && !HasComp<ActiveCanBeCarriedComponent>(ent)
            && !HasComp<ActiveCanBeCarriedComponent>(target) && !HasComp<ActiveCarrierComponent>(target)
            && !_pull.IsPulled(ent.Owner) && _blocker.CanInteract(ent.Owner, target)
            && _blocker.CanAttack(ent.Owner, target, (ent.Owner, melee)) && !IsProtectedFromGrab(ent.Owner, target);
    }

    private bool IsProtectedFromGrab(EntityUid user, EntityUid target)
    {
        var bypass = new SunriseGrabProtectionBypassEvent(user, target);
        RaiseLocalEvent(user, ref bypass);
        if (bypass.CanBypass)
            return false;

        TryComp<SunriseGrabProtectionComponent>(target, out var targetProtection);
        if (targetProtection?.PreventsGrab == true)
            return true;

        var meleeWeaponCount = 0;
        foreach (var held in _hands.EnumerateHeld(target))
        {
            if (TryComp<SunriseGrabProtectionComponent>(held, out var protection) && protection.PreventsGrab)
                return true;

            if (targetProtection is null || !IsMeleeWeaponForGrabDefense(held))
                continue;

            if (TryComp<WieldableComponent>(held, out var wieldable)
                && targetProtection.PreventsGrabWhenWielded
                && wieldable.Wielded
                && wieldable.FreeHandsRequired > 0)
                return true;

            if (targetProtection.MeleeWeaponsRequired > 0
                && ++meleeWeaponCount >= targetProtection.MeleeWeaponsRequired)
                return true;
        }

        return false;
    }

    private bool IsMeleeWeaponForGrabDefense(EntityUid item)
    {
        return !HasComp<GunComponent>(item)
               && HasComp<MeleeWeaponComponent>(item)
               && (!TryComp<SunriseGrabProtectionComponent>(item, out var protection)
                   || protection.CountsAsMeleeWeapon);
    }

    private bool HasMeleeGrabDefense(EntityUid target, SunriseGrabProtectionComponent protection)
    {
        var meleeWeaponCount = 0;
        foreach (var held in _hands.EnumerateHeld(target))
        {
            if (!IsMeleeWeaponForGrabDefense(held))
                continue;

            if (protection.PreventsGrabWhenWielded
                && TryComp<WieldableComponent>(held, out var wieldable)
                && wieldable.Wielded
                && wieldable.FreeHandsRequired > 0)
                return true;

            if (protection.MeleeWeaponsRequired > 0
                && ++meleeWeaponCount >= protection.MeleeWeaponsRequired)
                return true;
        }

        return false;
    }

    private void OnMeleeDefenseHandChanged(Entity<HandsComponent> ent, ref SunriseGrabDefenseHandChangedEvent args)
    {
        UpdateMeleeGrabDefenseAlert(ent.Owner);
    }

    private void UpdateMeleeGrabDefenseAlert(EntityUid target)
    {
        if (_timing.ApplyingState)
            return;

        if (TryComp<SunriseGrabProtectionComponent>(target, out var protection)
            && HasMeleeGrabDefense(target, protection))
        {
            _alerts.ShowAlert(target, MeleeGrabDefenseAlert);
            return;
        }

        _alerts.ClearAlert(target, MeleeGrabDefenseAlert);
    }

    private void DoGrab(Entity<PullerComponent> ent, EntityUid target, PullableComponent pulled, MeleeWeaponComponent melee)
    {
        var grab = EnsureComp<SunriseGrabbedComponent>(target);
        if (grab.Stage == SunriseGrabStage.Hard)
        {
            if (!_hands.TryGetEmptyHand(ent.Owner, out _)
                || !_virtual.TrySpawnVirtualItemInHand(target, ent.Owner, out _))
            {
                _popup.PopupEntity(Loc.GetString("sunrise-grab-hand"), ent.Owner, ent.Owner);
                return;
            }

        }

        melee.NextAttack = _timing.CurTime + TimeSpan.FromSeconds(1);
        DirtyField(ent.Owner, melee, nameof(MeleeWeaponComponent.NextAttack));
        _audio.PlayPvs(GrabSound, target);
        if (grab.Stage == SunriseGrabStage.Suffocate)
        {
            _stamina.TakeStaminaDamage(target, 10f, source: ent.Owner);
            return;
        }

        grab.Stage++;
        Dirty(target, grab);
        _adminLogger.Add(LogType.Action,
            grab.Stage == SunriseGrabStage.Suffocate ? LogImpact.Medium : LogImpact.Low,
            $"{ToPrettyString(ent.Owner):actor} changed grab on {ToPrettyString(target):subject} to {grab.Stage}");
        _alerts.ClearAlert(ent.Owner, ent.Comp.PullingAlert);
        _alerts.ClearAlert(target, pulled.PulledAlert);
        _alerts.ShowAlert(ent.Owner, Holding, (short)grab.Stage);
        ShowHeld((target, grab));
        _blocker.UpdateCanMove(target);
        _speed.RefreshMovementSpeedModifiers(ent.Owner);
        var color = grab.Stage switch
        {
            SunriseGrabStage.Soft => Color.Lime,
            SunriseGrabStage.Hard => Color.Yellow,
            SunriseGrabStage.Suffocate => Color.Red,
            _ => throw new ArgumentOutOfRangeException(nameof(grab.Stage)),
        };
        // Выражение [target] вызывает запрещённый в песочнице CollectionsMarshal.SetCount.
        _flash.RaiseEffect(color, new List<EntityUid> { target }, Filter.Pvs(target, entityManager: EntityManager));
    }

    private void ShowHeld(Entity<SunriseGrabbedComponent> ent)
    {
        var end = ent.Comp.NextEscape;
        _alerts.ShowAlert(ent.Owner, Held, (short)ent.Comp.Stage,
            end > _timing.CurTime ? (end - TimeSpan.FromSeconds(2), end) : null);
    }
}
