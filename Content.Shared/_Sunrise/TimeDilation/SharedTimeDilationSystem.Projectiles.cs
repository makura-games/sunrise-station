using Content.Shared.Movement.Events;
using Content.Shared.Projectiles;
using Content.Shared.Throwing;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;


namespace Content.Shared._Sunrise.TimeDilation;

public sealed partial class SharedTimeDilationSystem
{
    [Dependency] private ThrownItemSystem _throwing = default!;
    [Dependency] private EntityQuery<ProjectileComponent> _projectileQuery = default!;
    [Dependency] private EntityQuery<ThrownItemComponent> _thrownQuery = default!;

    private void SetProjectileMultiplier(EntityUid uid, float multiplier)
    {
        if (multiplier == 1f)
        {
            RemComp<TimeDilatedPhysicsComponent>(uid);
            return;
        }

        if (!_physicsQuery.TryComp(uid, out var physics))
            return;

        if (!_dilatedPhysicsQuery.TryComp(uid, out var dilated))
        {
            if (physics.BodyType == BodyType.Static)
                return;

            dilated = AddComp<TimeDilatedPhysicsComponent>(uid);
        }

        ApplyProjectileMultiplier(uid, physics, dilated, multiplier);
    }

    private void ApplyProjectileMultiplier(EntityUid uid, PhysicsComponent physics, TimeDilatedPhysicsComponent dilated, float multiplier)
    {
        var previous = dilated.Multiplier;
        if (previous == multiplier)
            return;

        if (_thrownQuery.TryComp(uid, out var thrown))
            _throwing.SetFlightTimeScale((uid, thrown), multiplier);

        if (multiplier == 0f)
        {
            // Сохраняем скорость перед остановкой с учётом торможения и столкновений в поле.
            dilated.LinearVelocity = physics.LinearVelocity / previous;
            dilated.AngularVelocity = physics.AngularVelocity / previous;
            dilated.BodyType = physics.BodyType;
            dilated.Multiplier = 0f;
            _physics.SetBodyType(uid, BodyType.Static, body: physics);
            return;
        }

        var linear = previous == 0f ? dilated.LinearVelocity : physics.LinearVelocity / previous;
        var angular = previous == 0f ? dilated.AngularVelocity : physics.AngularVelocity / previous;
        dilated.Multiplier = multiplier;

        if (previous == 0f)
            _physics.SetBodyType(uid, dilated.BodyType, body: physics);

        _physics.SetLinearVelocity(uid, linear * multiplier, body: physics);
        _physics.SetAngularVelocity(uid, angular * multiplier, body: physics);
        _physics.WakeBody(uid, body: physics);
    }

    private void OnPhysicsShutdown(Entity<TimeDilatedPhysicsComponent> ent, ref ComponentShutdown args)
    {
        if (TerminatingOrDeleted(ent.Owner) || !_physicsQuery.TryComp(ent.Owner, out var physics))
            return;

        ApplyProjectileMultiplier(ent.Owner, physics, ent.Comp, 1f);
    }

    private void UpdateDilatedProjectile(EntityUid uid, float frameTime, float multiplier)
    {
        if (_thrownQuery.TryComp(uid, out var thrown))
            _throwing.SetFlightTimeScale((uid, thrown), multiplier);

        if (multiplier > 0f && _physicsQuery.TryComp(uid, out var physics))
        {
            if (!physics.Awake)
                _physics.WakeBody(uid, body: physics);

            // Малая скорость в поле не означает, что бросок закончился.
            if (thrown != null && !thrown.Landed)
                _physics.SetSleepTime(physics, 0f);
        }

        if (_projectileQuery.TryComp(uid, out var projectile) && projectile.WhenToStopIgnoringShooter > _timing.CurTime)
        {
            projectile.WhenToStopIgnoringShooter += TimeSpan.FromSeconds(frameTime * (1f - multiplier));
            Dirty(uid, projectile);
        }
    }

    private void OnTileFriction(Entity<TimeDilationComponent> ent, ref TileFrictionEvent args)
    {
        if (IsActive(ent.Owner, ent.Comp))
            args.TimeScale *= ent.Comp.ProjectileSpeed;
    }
}
