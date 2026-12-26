using Content.Server.Shuttles.Components;
using Robust.Shared.Physics.Collision.Shapes;

// ReSharper disable once CheckNamespace
namespace Content.Server.Shuttles.Systems;

public sealed partial class ThrusterSystem
{
    [Dependency] private EntityLookupSystem _exhaustLookup = default!;
    [Dependency] private SharedTransformSystem _exhaustTransform = default!;

    private void DamageStructuresInExhaust(EntityUid uid, ThrusterComponent component)
    {
        if (component.BurnPoly.Count == 0 || component.Damage == null)
            return;

        var shape = new PolygonShape();
        shape.Set(component.BurnPoly);
        var xform = Transform(uid);
        var (position, rotation) = _exhaustTransform.GetWorldPositionRotation(xform);
        var targets = new HashSet<EntityUid>();
        _exhaustLookup.GetEntitiesIntersecting(xform.MapID, shape,
            new Robust.Shared.Physics.Transform(position, rotation), targets, LookupFlags.Static);

        foreach (var target in targets)
        {
            if (target != uid && !component.Colliding.Contains(target))
                _damageable.TryChangeDamage(target, component.Damage);
        }
    }
}