using System.Numerics;
using Content.Shared._Sunrise.Movement.Carrying;
using Content.Shared._Sunrise.Movement.Pulling;
using Content.Shared.ActionBlocker;
using Content.Shared.Administration.Logs;
using Content.Shared.Alert;
using Content.Shared.Buckle.Components;
using Content.Shared.CombatMode;
using Content.Shared.Cuffs;
using Content.Shared.Cuffs.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.Database;
using Content.Shared.Effects;
using Content.Shared.Hands;
using Content.Shared.Hands.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Inventory;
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
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Input.Binding;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Shared._Sunrise.Combat;

public sealed partial class SharedGrabSystem : EntitySystem
{
    [Dependency] private SharedCombatActionSystem _actions = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedPullingAnimationSystem _pullAnimation = default!;
    [Dependency] private PullingSystem _pull = default!;
    [Dependency] private ISharedAdminLogManager _adminLogger = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private InventorySystem _inventory = default!;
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
        SubscribeLocalEvent<PullerComponent, StartBeingCarryAttemptEvent>(OnHolderCarried);
        SubscribeLocalEvent<SunriseGrabbedComponent, BuckleAttemptEvent>(OnBuckle);
        SubscribeLocalEvent<SunriseGrabbedComponent, StartBeingCarryAttemptEvent>(OnCarried);
        SubscribeLocalEvent<SunriseGrabbedComponent, BeingPulledAttemptEvent>(OnTakeover);
        SubscribeLocalEvent<ThrownItemComponent, BeingPulledAttemptEvent>(OnThrownPullAttempt);
        SubscribeLocalEvent<SunriseGrabbedComponent, UpdateCanMoveEvent>(OnMove);
        SubscribeLocalEvent<SunriseGrabbedComponent, MoveInputEvent>(OnMoveInput, after: [typeof(PullingSystem)]);
        SubscribeLocalEvent<SunriseGrabbedComponent, SpeakAttemptEvent>(OnSpeak);
        SubscribeLocalEvent<SunriseGrabbedComponent, AttemptStopPullingEvent>(OnStopAttempt,
            [typeof(PullingSystem)], [typeof(SharedCuffableSystem)]);
        SubscribeLocalEvent<SunriseGrabbedComponent, PullStoppedMessage>(OnStopped);
        InitializeProtection();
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
        if (args.Handled || !_combat.IsInCombatMode(ent.Owner) || !HasComp<MobStateComponent>(args.Target))
            return;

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

    private void OnHolderCarried(Entity<PullerComponent> ent, ref StartBeingCarryAttemptEvent args)
    {
        if (HasComp<SunriseGrabbedComponent>(ent.Comp.Pulling))
            args.Cancelled = true;
    }

    private void OnBuckle(Entity<SunriseGrabbedComponent> ent, ref BuckleAttemptEvent args)
    {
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
        if (args.Cancelled || ent.Comp.Pulling is not { } target || !HasComp<SunriseGrabbedComponent>(target)
            || !TryComp<VirtualItemComponent>(args.ItemUid, out var item) || item.BlockingEntity != target)
            return;

        args.Cancelled = true;
        // Обычный бросок из руки сохраняет правила уже установленного захвата.
        TryCombatThrow(ent.Owner, target, args.Direction, new(GrabThrowDistance, GrabThrowSpeed, CheckGrabProtection: false));
    }

    /// <summary>
    /// Бросает цель с обработкой столкновений. Длина вектора задаёт дальность до ограничения.
    /// При броске без захвата нельзя разорвать чужое удержание.
    /// </summary>
    public bool TryCombatThrow(EntityUid user, EntityUid target, Vector2 direction,
        SunriseCombatThrowSettings settings)
    {
        if (!CanCombatThrow(user, target, direction, settings, out var pulled))
            return false;

        var length = MathF.Min(direction.Length(), settings.MaxDistance);
        if (settings.ScaleByMass)
            length *= _contest.ThrowRangeFactor(user, target);
        length = MathF.Min(length, settings.MaxDistance);

        // Проверяем заранее то, что может отказать до создания ThrownItemComponent.
        if (!TryComp<Robust.Shared.Physics.Components.PhysicsComponent>(target, out var physics)
            || (physics.BodyType & (Robust.Shared.Physics.BodyType.Dynamic | Robust.Shared.Physics.BodyType.KinematicController)) == 0)
            return false;

        if (!DoCombatThrow(user, target, direction.Normalized() * length, settings.Speed))
            return false;

        if (pulled.Puller == user && !_pull.TryStopPull(target, pulled, user))
            return false;

        return true;
    }

    /// <summary>Проверяет возможность броска по текущему состоянию захвата.</summary>
    public bool CanCombatThrow(EntityUid user, EntityUid target, Vector2 direction,
        SunriseCombatThrowSettings settings, out PullableComponent pulled)
    {
        pulled = default!;
        if (_net.IsClient || user == target || !float.IsFinite(direction.LengthSquared())
            || direction.LengthSquared() < 0.0001f || !float.IsFinite(settings.MaxDistance) || settings.MaxDistance <= 0
            || !float.IsFinite(settings.Speed) || settings.Speed <= 0 || !_combat.IsInCombatMode(user)
            || !TryComp<PullableComponent>(target, out var pullable)
            || !HasComp<MobStateComponent>(target) || HasComp<ThrownItemComponent>(target)
            || Transform(target).Anchored || TryComp<BuckleComponent>(target, out var buckle) && buckle.Buckled
            || !_blocker.CanAttack(user, target) || settings.CheckGrabProtection && HasGrabProtection(target))
            return false;

        pulled = pullable;
        if (pullable.Puller == null)
            return !settings.RequireGrab && _interaction.InRangeUnobstructed(user, target);

        return pullable.Puller == user && TryComp<PullerComponent>(user, out var holder) && holder.Pulling == target
            && TryComp<SunriseGrabbedComponent>(target, out var grab)
            && grab.Stage >= SunriseGrabStage.Hard;
    }

    private bool DoCombatThrow(EntityUid user, EntityUid target, Vector2 direction, float speed)
    {
        if (!_throwing.TryThrow(target, direction, speed, user, pushbackRatio: 0f, compensateFriction: false, doSpin: false)
            || !TryComp<ThrownItemComponent>(target, out var thrown))
            return false;

        thrown.SunriseCombatImpact = true;
        Dirty(target, thrown);
        thrown.SunriseGrabContacts = [];
        return true;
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

    /// <summary>Усиливает собственный захват приёмом без повторного ввода и изменения отката атаки.</summary>
    public bool TryTightenGrab(EntityUid user, EntityUid target, SunriseGrabStage stage)
    {
        return CanTightenGrab(user, target, stage) && TryComp<PullerComponent>(user, out var puller)
            && TryGrab((user, puller), target, stage);
    }

    /// <summary>Проверяет принадлежность захвата, защиту и свободную руку до выполнения приёма.</summary>
    public bool CanTightenGrab(EntityUid user, EntityUid target, SunriseGrabStage stage)
    {
        return _net.IsServer && TryComp<PullerComponent>(user, out var puller) && puller.Pulling == target
            && TryComp<PullableComponent>(target, out var pulled) && pulled.Puller == user
            && TryComp<SunriseGrabbedComponent>(target, out var grab) && stage > grab.Stage
            && stage is SunriseGrabStage.Hard or SunriseGrabStage.Suffocate
            && _interaction.InRangeUnobstructed(user, target)
            && TryComp<MeleeWeaponComponent>(user, out var melee) && CanGrab((user, puller), target, melee, true)
            && (!_hands.TryGetActiveItem(user, out var active) || !HasComp<HandcuffComponent>(active))
            && (stage != SunriseGrabStage.Suffocate || _hands.TryGetEmptyHand(user, out _));
    }

    private bool TryGrab(Entity<PullerComponent> ent, EntityUid target, SunriseGrabStage? requested = null)
    {
        if (!TryComp<MeleeWeaponComponent>(ent, out var melee) || !CanGrab(ent, target, melee, requested != null))
            return false;

        if (_hands.TryGetActiveItem(ent.Owner, out var active) && HasComp<HandcuffComponent>(active))
        {
            _popup.PopupEntity(Loc.GetString("sunrise-grab-cuffs"), ent.Owner, ent.Owner);
            return false;
        }

        // Первую руку обычно занимает PullingSystem. При подтягивании хвостом обе руки свободны.
        var needsGrabHand = TryComp<SunriseGrabbedComponent>(target, out var grab)
            ? grab.Stage != SunriseGrabStage.Suffocate && (requested == SunriseGrabStage.Suffocate || grab.Stage == SunriseGrabStage.Hard)
            : !ent.Comp.NeedsHands;
        if (needsGrabHand && !_hands.TryGetEmptyHand(ent.Owner, out _))
        {
            _popup.PopupEntity(Loc.GetString("sunrise-grab-hand"), ent.Owner, ent.Owner);
            return false;
        }

        var startingPull = ent.Comp.Pulling != target;
        if (startingPull && !_pull.TryStartPull(ent.Owner, target))
            return false;

        if (ent.Comp.Pulling != target || !TryComp<PullableComponent>(target, out var pulled)
            || pulled.Puller != ent.Owner)
            return false;

        if (needsGrabHand && !_virtual.TrySpawnVirtualItemInHand(target, ent.Owner))
        {
            if (startingPull)
                _pull.TryStopPull(target, pulled, ent.Owner);
            return false;
        }

        DoGrab(ent, target, pulled, melee, requested);
        return true;
    }

    private bool CanGrab(Entity<PullerComponent> ent, EntityUid target, MeleeWeaponComponent melee, bool internalChange)
    {
        return ent.Owner != target && _combat.IsInCombatMode(ent.Owner)
            && (internalChange || _timing.CurTime >= melee.NextAttack) && _mob.IsAlive(ent.Owner)
            && HasComp<MobStateComponent>(target) && HasComp<HandsComponent>(ent)
            && !HasComp<ActiveCarrierComponent>(ent) && !HasComp<ActiveCanBeCarriedComponent>(ent)
            && !HasComp<ActiveCanBeCarriedComponent>(target) && !HasComp<ActiveCarrierComponent>(target)
            && !_pull.IsPulled(ent.Owner) && _blocker.CanInteract(ent.Owner, target)
            && _blocker.CanAttack(ent.Owner, target, (ent.Owner, melee)) && !HasGrabProtection(target);
    }

    private void DoGrab(Entity<PullerComponent> ent, EntityUid target, PullableComponent pulled,
        MeleeWeaponComponent melee, SunriseGrabStage? requested)
    {
        var grab = EnsureComp<SunriseGrabbedComponent>(target);
        if (requested == null)
        {
            melee.NextAttack = _timing.CurTime + TimeSpan.FromSeconds(1);
            DirtyField(ent.Owner, melee, nameof(MeleeWeaponComponent.NextAttack));
        }
        _audio.PlayPvs(GrabSound, target);
        if (grab.Stage == SunriseGrabStage.Suffocate)
        {
            _stamina.TakeStaminaDamage(target, 10f, source: ent.Owner);
            _actions.ResolveAction(new(_actions.NextId(), ent.Owner, target, SunriseCombatAction.GrabRepeat,
                PreviousStage: SunriseGrabStage.Suffocate, Stage: SunriseGrabStage.Suffocate));
            return;
        }

        SunriseGrabStage? previous = grab.Stage == default ? null : grab.Stage;
        var hardStart = previous == null && _inventory.TryGetSlotEntity(ent.Owner, "gloves", out var gloves)
            && HasComp<SunriseHardGrabComponent>(gloves);
        grab.Stage = requested ?? (hardStart ? SunriseGrabStage.Hard : grab.Stage + 1);
        Dirty(target, grab);
        _pullAnimation.UpdateGrabVisuals(target, grab.Stage);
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
            SunriseGrabStage.Soft => Color.Yellow,
            SunriseGrabStage.Hard => Color.FromHex("#FF8080"),
            SunriseGrabStage.Suffocate => Color.Red,
            _ => throw new ArgumentOutOfRangeException(nameof(grab.Stage)),
        };
        // Выражение [target] вызывает запрещённый в песочнице CollectionsMarshal.SetCount.
        _flash.RaiseEffect(color, new List<EntityUid> { target }, Filter.Pvs(target, entityManager: EntityManager));
        // Обработчик может сразу освободить цель и удалить компонент.
        _actions.ResolveAction(new(_actions.NextId(), ent.Owner, target, SunriseCombatAction.Grab,
            PreviousStage: previous, Stage: grab.Stage, Internal: requested != null));
    }

    private void ShowHeld(Entity<SunriseGrabbedComponent> ent)
    {
        var end = ent.Comp.NextEscape;
        _alerts.ShowAlert(ent.Owner, Held, (short)ent.Comp.Stage,
            end > _timing.CurTime ? (end - TimeSpan.FromSeconds(2), end) : null);
    }
}
