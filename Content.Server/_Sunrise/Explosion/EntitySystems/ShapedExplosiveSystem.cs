using Content.Server._Sunrise.Explosion.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.Mobs.Components;
using Content.Shared.Sticky;
using Content.Shared.Sticky.Components;
using Content.Shared.Trigger.Systems;
using Robust.Shared.Map;

namespace Content.Server._Sunrise.Explosion.EntitySystems;

/// <summary>
/// Направляет взрыв приклеенного заряда за поверхность крепления с учётом поворота грида.
/// </summary>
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
        ent.Comp.DirectionGrid = null;
    }

    /// <summary>
    /// Запоминает направление от установщика к поверхности крепления в координатах её грида.
    /// </summary>
    public bool TrySetDirection(Entity<ShapedExplosiveComponent> ent, EntityUid user, EntityUid target)
    {
        ent.Comp.Direction = null;
        ent.Comp.DirectionGrid = null;
        if (!CanSetDirection(user, target, out var direction, out var grid))
            return false;

        ent.Comp.Direction = direction;
        ent.Comp.DirectionGrid = grid;
        return true;
    }

    /// <summary>
    /// Смещает эпицентр и наносит дополнительный урон поверхности.
    /// </summary>
    public bool TryPrepareExplosion(EntityUid uid, ref MapCoordinates epicenter, EntityUid? user)
    {
        if (!TryComp<ShapedExplosiveComponent>(uid, out var shaped) || !CanOffsetExplosion(uid, shaped, out var target))
            return false;

        var direction = shaped.Direction!.Value;
        if (shaped.DirectionGrid is { } grid)
            direction += _transform.GetWorldRotation(grid);

        epicenter = new MapCoordinates(
            epicenter.Position + direction.ToWorldVec() * shaped.ExplosionOffset,
            epicenter.MapId);
        if (shaped.DirectStructuralDamage != null)
        {
            _damageable.TryChangeDamage((target, null), shaped.DirectStructuralDamage,
                origin: user ?? uid, ignoreVariance: true);
        }

        return true;
    }

    private bool CanSetDirection(EntityUid user, EntityUid target, out Angle direction, out EntityUid? grid)
    {
        direction = Angle.Zero;
        grid = null;
        if (!TryComp(user, out TransformComponent? userTransform) ||
            !TryComp(target, out TransformComponent? targetTransform) ||
            userTransform.MapID != targetTransform.MapID || HasComp<MobStateComponent>(target))
            return false;

        grid = targetTransform.GridUid;
        var userPosition = _transform.GetWorldPosition(userTransform);
        var targetPosition = _transform.GetWorldPosition(targetTransform);
        var rotation = _transform.GetWorldRotation(userTransform);
        if (grid is { } gridUid)
        {
            // Округляем уже в координатах грида, чтобы заряд шёл вдоль его тайлов.
            userPosition = _transform.ToCoordinates(gridUid, new MapCoordinates(userPosition, userTransform.MapID)).Position;
            targetPosition = _transform.ToCoordinates(gridUid, new MapCoordinates(targetPosition, targetTransform.MapID)).Position;
            rotation -= _transform.GetWorldRotation(gridUid);
        }

        var delta = targetPosition - userPosition;
        // При совпадении позиций используем направление взгляда установщика.
        direction = delta.IsLengthZero() ? rotation : delta.ToWorldAngle();
        direction = direction.RoundToCardinalAngle();
        return true;
    }

    private bool CanOffsetExplosion(EntityUid uid, ShapedExplosiveComponent shaped, out EntityUid target)
    {
        target = default;
        if (shaped.Direction == null ||
            !TryComp<StickyComponent>(uid, out var sticky) || sticky.StuckTo is not { } stuckTo ||
            !Exists(stuckTo) || TerminatingOrDeleted(stuckTo) ||
            HasComp<MobStateComponent>(stuckTo) ||
            Transform(stuckTo).GridUid != shaped.DirectionGrid ||
            shaped.DirectionGrid is { } grid && (!Exists(grid) || TerminatingOrDeleted(grid)) ||
            Transform(uid).ParentUid != stuckTo)
            return false;

        target = stuckTo;
        return true;
    }
}
