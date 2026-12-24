using Content.Shared.Projectiles;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Events;
using Robust.Shared.Physics.Systems;

namespace Content.Server._Sunrise.Projectiles;

/// <summary>
/// Замедляет и ослабляет снаряды внутри гасящих полей и возвращает им силу на выходе.
/// </summary>
public sealed partial class ProjectileDampenerFieldSystem : EntitySystem
{
    [Dependency] private SharedPhysicsSystem _physics = default!;

    [Dependency] private EntityQuery<PhysicsComponent> _physicsQuery;
    [Dependency] private EntityQuery<ProjectileComponent> _projectileQuery;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<ProjectileDampenerFieldComponent, StartCollideEvent>(OnStartCollide);
        SubscribeLocalEvent<ProjectileDampenerFieldComponent, EndCollideEvent>(OnEndCollide);
    }

    private void OnStartCollide(Entity<ProjectileDampenerFieldComponent> ent, ref StartCollideEvent args)
    {
        if (!_projectileQuery.TryComp(args.OtherEntity, out var projectile)
            || projectile.ProjectileSpent
            || HasComp<DampenedProjectileComponent>(args.OtherEntity))
        {
            return;
        }

        var dampened = AddComp<DampenedProjectileComponent>(args.OtherEntity);
        dampened.Field = ent;
        dampened.SpeedModifier = ent.Comp.SpeedModifier;
        dampened.DamageModifier = ent.Comp.DamageModifier;

        ModifyProjectile((args.OtherEntity, projectile), ent.Comp.SpeedModifier, ent.Comp.DamageModifier);
    }

    private void OnEndCollide(Entity<ProjectileDampenerFieldComponent> ent, ref EndCollideEvent args)
    {
        if (TerminatingOrDeleted(args.OtherEntity)
            || !TryComp<DampenedProjectileComponent>(args.OtherEntity, out var dampened)
            || dampened.Field != ent.Owner)
        {
            return;
        }

        RemComp(args.OtherEntity, dampened);

        if (_projectileQuery.TryComp(args.OtherEntity, out var projectile))
            ModifyProjectile((args.OtherEntity, projectile), 1f / dampened.SpeedModifier, 1f / dampened.DamageModifier);
    }

    private void ModifyProjectile(Entity<ProjectileComponent> projectile, float speedModifier, float damageModifier)
    {
        projectile.Comp.Damage *= damageModifier;

        if (_physicsQuery.TryComp(projectile, out var physics))
            _physics.SetLinearVelocity(projectile, physics.LinearVelocity * speedModifier, body: physics);
    }
}
