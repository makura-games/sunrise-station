using Content.Server._Sunrise.Explosion.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.Sticky;
using Content.Shared.Sticky.Components;
using Content.Shared.Trigger.Systems;
using Robust.Shared.Map;

namespace Content.Server._Sunrise.Explosion.EntitySystems;

public sealed partial class ShapedExplosiveSystem : EntitySystem
{
    [Dependency] private DamageableSystem _damageable = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<ShapedExplosiveComponent, EntityStuckEvent>(OnStuck, before: [typeof(TriggerOnStuckSystem)]);
        SubscribeLocalEvent<ShapedExplosiveComponent, EntityUnstuckEvent>(OnUnstuck);
    }

    private void OnStuck(Entity<ShapedExplosiveComponent> ent, ref EntityStuckEvent args)
    {
        TrySetDirection(ent, args.User, args.Target);
    }

    private void OnUnstuck(Entity<ShapedExplosiveComponent> ent, ref EntityUnstuckEvent args)
    {
        ent.Comp.Direction = null;
    }

    /// <summary>
    /// Запоминает мировое направление от установщика к поверхности крепления.
    /// </summary>
    public bool TrySetDirection(Entity<ShapedExplosiveComponent> ent, EntityUid user, EntityUid target)
    {
        ent.Comp.Direction = null;
        if (!CanSetDirection(user, target, out var direction))
            return false;

        ent.Comp.Direction = direction;
        return true;
    }

    /// <summary>
    /// Смещает эпицентр и наносит дополнительный урон поверхности.
    /// </summary>
    public bool TryPrepareExplosion(EntityUid uid, ref MapCoordinates epicenter, EntityUid? user)
    {
        if (!TryComp<ShapedExplosiveComponent>(uid, out var shaped) || !CanOffsetExplosion(uid, shaped, out var target))
            return false;

        epicenter = new MapCoordinates(
            epicenter.Position + shaped.Direction!.Value.ToWorldVec() * shaped.ExplosionOffset,
            epicenter.MapId);
        if (shaped.DirectStructuralDamage != null)
        {
            _damageable.TryChangeDamage((target, null), shaped.DirectStructuralDamage,
                origin: user ?? uid, ignoreVariance: true);
        }

        return true;
    }

    private bool CanSetDirection(EntityUid user, EntityUid target, out Angle direction)
    {
        direction = Angle.Zero;
        if (!TryComp(user, out TransformComponent? userTransform) ||
            !TryComp(target, out TransformComponent? targetTransform) ||
            userTransform.MapID != targetTransform.MapID)
            return false;

        var delta = _transform.GetWorldPosition(targetTransform) - _transform.GetWorldPosition(userTransform);
        // При совпадении позиций используем направление взгляда установщика.
        direction = delta.IsLengthZero() ? _transform.GetWorldRotation(userTransform) : delta.ToWorldAngle();
        direction = direction.RoundToCardinalAngle();
        return true;
    }

    private bool CanOffsetExplosion(EntityUid uid, ShapedExplosiveComponent shaped, out EntityUid target)
    {
        target = default;
        if (shaped.Direction == null ||
            !TryComp<StickyComponent>(uid, out var sticky) || sticky.StuckTo is not { } stuckTo ||
            !Exists(stuckTo) || TerminatingOrDeleted(stuckTo) ||
            Transform(uid).ParentUid != stuckTo)
            return false;

        target = stuckTo;
        return true;
    }
}
