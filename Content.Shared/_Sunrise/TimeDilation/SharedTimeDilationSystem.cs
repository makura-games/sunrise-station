using System.Numerics;
using Content.Shared.ActionBlocker;
using Content.Shared.Movement.Events;
using Content.Shared.Movement.Systems;
using Content.Shared.Throwing;
using Content.Shared.Weapons.Melee;
using Content.Shared.Weapons.Melee.Events;
using Robust.Shared.GameStates;
using Robust.Shared.Network;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Timing;

namespace Content.Shared._Sunrise.TimeDilation;

/// <summary>Учитывает независимые источники замедления и синхронизирует их результат с клиентом.</summary>
public sealed partial class SharedTimeDilationSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private INetManager _net = default!;
    [Dependency] private MovementSpeedModifierSystem _movement = default!;
    [Dependency] private ActionBlockerSystem _blocker = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private EntityQuery<TimeDilationComponent> _dilationQuery = default!;
    [Dependency] private EntityQuery<TimeDilatedPhysicsComponent> _dilatedPhysicsQuery = default!;
    [Dependency] private EntityQuery<PhysicsComponent> _physicsQuery = default!;

    private int _activeClocks;

    public override void Initialize()
    {
        UpdatesBefore.Add(typeof(ThrownItemSystem));
        SubscribeLocalEvent<TimeDilationComponent, ComponentStartup>(OnClockStartup);
        SubscribeLocalEvent<TimeDilationComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<TimeDilationComponent, TileFrictionEvent>(OnTileFriction);
        SubscribeLocalEvent<TimeDilationComponent, AfterAutoHandleStateEvent>(OnAfterState);
        SubscribeLocalEvent<TimeDilationComponent, RefreshMovementSpeedModifiersEvent>(OnRefreshMovement);
        SubscribeLocalEvent<TimeDilationComponent, RefreshWeightlessModifiersEvent>(OnRefreshWeightlessMovement);
        SubscribeLocalEvent<TimeDilationComponent, UpdateCanMoveEvent>(OnUpdateCanMove);
        SubscribeLocalEvent<MeleeWeaponComponent, GetMeleeAttackRateEvent>(OnAttackRate);
        SubscribeLocalEvent<TimeDilatedPhysicsComponent, ComponentShutdown>(OnPhysicsShutdown);
        InitializeFields();
        InitializeTimers();
        InitializeHitscans();
    }

    /// <summary>
    /// Устанавливает или обновляет вклад источника до указанного времени сервера.
    /// Значение <see langword="null"/> задаёт управляемый источник, который снимается явным вызовом <see cref="RemoveSource"/>
    /// и не должен преждевременно истекать в окне клиентского предикта.
    /// </summary>
    public void Apply(EntityUid target, EntityUid source, TimeSpan? expiresAt, TimeDilationModifiers modifiers)
    {
        if (!TimeDilationModifiers.IsValid(modifiers.Movement) ||
            !TimeDilationModifiers.IsValid(modifiers.MeleeAttackRate) ||
            !TimeDilationModifiers.IsValid(modifiers.ProjectileSpeed) ||
            !TimeDilationModifiers.IsValid(modifiers.TimerSpeed))
            throw new ArgumentOutOfRangeException(nameof(modifiers), modifiers, "Time dilation modifiers must be finite and within [0, 1].");

        if (!_net.IsServer || TerminatingOrDeleted(target) || TerminatingOrDeleted(source))
            return;

        if ((expiresAt is { } expiry && expiry <= _timing.CurTime) || modifiers == TimeDilationModifiers.Normal)
        {
            RemoveSource(target, source);
            return;
        }

        var comp = EnsureComp<TimeDilationComponent>(target);
        comp.Sources[source] = modifiers;
        if (expiresAt is { } expiration)
            comp.SourceExpirations[source] = expiration;
        else
            comp.SourceExpirations.Remove(source);
        Recalculate(target, comp);
    }

    /// <summary>Снимает вклад одного источника и пересчитывает оставшиеся множители.</summary>
    public void RemoveSource(EntityUid target, EntityUid source)
    {
        if (!_net.IsServer || !_dilationQuery.TryComp(target, out var comp) || !comp.Sources.Remove(source))
            return;

        comp.SourceExpirations.Remove(source);
        Recalculate(target, comp);
    }

    private void Recalculate(EntityUid uid, TimeDilationComponent comp)
    {
        if (comp.Sources.Count == 0)
        {
            RemComp(uid, comp);
            return;
        }

        var effective = TimeDilationModifiers.Normal;
        TimeSpan? expiresAt = null;
        var hasPersistentSource = false;
        foreach (var (source, modifiers) in comp.Sources)
        {
            effective = effective.Min(modifiers);
            if (hasPersistentSource)
                continue;

            if (!comp.SourceExpirations.TryGetValue(source, out var expiry))
            {
                hasPersistentSource = true;
                expiresAt = null;
                continue;
            }

            if (expiresAt == null || expiry > expiresAt.Value)
                expiresAt = expiry;
        }

        // Таймер снаряда также учитывает множитель полёта.
        var timerSpeed = Math.Min(effective.TimerSpeed, effective.ProjectileSpeed);
        var timerSpeedChanged = comp.TimerSpeed != timerSpeed;
        var movementChanged = comp.Movement != effective.Movement;
        var stopMovement = movementChanged && effective.Movement == 0f;
        if (!movementChanged && comp.MeleeAttackRate == effective.MeleeAttackRate &&
            comp.ProjectileSpeed == effective.ProjectileSpeed && !timerSpeedChanged && comp.ExpiresAt == expiresAt)
            return;

        comp.Movement = effective.Movement;
        comp.MeleeAttackRate = effective.MeleeAttackRate;
        comp.ProjectileSpeed = effective.ProjectileSpeed;
        comp.TimerSpeed = timerSpeed;
        comp.ExpiresAt = expiresAt;
        Dirty(uid, comp);
        SetProjectileMultiplier(uid, comp.ProjectileSpeed);
        if (timerSpeedChanged)
            RaiseTimerSpeedChanged(uid);

        if (movementChanged)
            RefreshMovement(uid);
        if (stopMovement && !_dilatedPhysicsQuery.HasComp(uid) && _physicsQuery.TryComp(uid, out var physics))
            _physics.SetLinearVelocity(uid, Vector2.Zero, body: physics);
    }

    private void OnClockStartup(Entity<TimeDilationComponent> ent, ref ComponentStartup args)
    {
        _activeClocks++;
    }

    private void OnShutdown(Entity<TimeDilationComponent> ent, ref ComponentShutdown args)
    {
        _activeClocks--;
        if (TerminatingOrDeleted(ent.Owner))
            return;

        RefreshMovement(ent.Owner);
        if (!_net.IsServer)
            return;

        if (ent.Comp.TimerSpeed != 1f)
            RaiseTimerSpeedChanged(ent.Owner);

        RemComp<TimeDilatedPhysicsComponent>(ent.Owner);
    }

    private void OnAfterState(Entity<TimeDilationComponent> ent, ref AfterAutoHandleStateEvent args)
    {
        ent.Comp.ClientExpired = !IsActive(ent.Owner, ent.Comp);
        RefreshMovement(ent.Owner);
    }

    private bool IsActive(EntityUid uid, TimeDilationComponent comp) =>
        comp.LifeStage < ComponentLifeStage.Stopping &&
        (_net.IsServer || Paused(uid) || comp.ExpiresAt == null || _timing.CurTime < comp.ExpiresAt.Value);

    private void RefreshMovement(EntityUid uid)
    {
        _movement.RefreshMovementModifiers(uid);
        _blocker.UpdateCanMove(uid);
    }

    private void OnRefreshMovement(EntityUid uid, TimeDilationComponent comp, RefreshMovementSpeedModifiersEvent args)
    {
        if (IsActive(uid, comp))
            args.ModifySpeed(comp.Movement, comp.Movement);
    }

    private void OnRefreshWeightlessMovement(Entity<TimeDilationComponent> ent, ref RefreshWeightlessModifiersEvent args)
    {
        if (IsActive(ent.Owner, ent.Comp))
            args.ModifyAcceleration(1f, ent.Comp.Movement);
    }

    private void OnUpdateCanMove(EntityUid uid, TimeDilationComponent comp, UpdateCanMoveEvent args)
    {
        if (comp.Movement == 0f && IsActive(uid, comp))
            args.Cancel();
    }

    private void OnAttackRate(Entity<MeleeWeaponComponent> ent, ref GetMeleeAttackRateEvent args)
    {
        if (_dilationQuery.TryComp(args.User, out var comp) && IsActive(args.User, comp))
            args.Multipliers *= comp.MeleeAttackRate;
    }

    public override void Update(float frameTime)
    {
        if (_net.IsServer)
        {
            UpdateFields();
            UpdateHitscans(frameTime);
        }

        UpdateAudioDilation(frameTime);
        if (_activeClocks == 0)
            return;

        var query = EntityQueryEnumerator<TimeDilationComponent>();
        while (query.MoveNext(out var uid, out var comp))
        {
            if (!_net.IsServer)
            {
                var expired = !IsActive(uid, comp);
                if (expired != comp.ClientExpired)
                {
                    comp.ClientExpired = expired;
                    RefreshMovement(uid);
                }

                ExtendTimers(uid, comp, frameTime);
                continue;
            }

            var changed = false;
            foreach (var source in comp.Sources.Keys)
            {
                var expired = comp.SourceExpirations.TryGetValue(source, out var expiresAt) && _timing.CurTime >= expiresAt;
                if (!expired && !TerminatingOrDeleted(source))
                    continue;

                comp.SourceExpirations.Remove(source);
                changed |= comp.Sources.Remove(source);
            }

            if (changed)
                Recalculate(uid, comp);

            ExtendTimers(uid, comp, frameTime);

            if (_dilatedPhysicsQuery.TryComp(uid, out var physics))
                UpdateDilatedProjectile(uid, frameTime, physics.Multiplier);
        }
    }
}
