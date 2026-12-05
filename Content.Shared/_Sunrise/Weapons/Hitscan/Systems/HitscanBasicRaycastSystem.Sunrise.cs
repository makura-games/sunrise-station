using System.Numerics;
using Content.Shared._Starlight.Weapons.Cover.Systems;
using Content.Shared.Damage.Components;
using Content.Shared.Physics;
using Robust.Shared.Map;
using Robust.Shared.Physics;
using Robust.Shared.Utility;

// ReSharper disable once CheckNamespace
namespace Content.Shared.Weapons.Hitscan.Systems;

public sealed partial class HitscanBasicRaycastSystem
{
    [Dependency] private SharedProjectileCoverSystem _cover = default!;

    private RayCastResults? FindCoverHit(EntityUid shot, EntityUid shooter, EntityUid ignored, EntityUid? target, MapCoordinates from,
        Vector2 direction, RayCastResults? original, float maxDistance)
    {
        var distance = original?.Distance ?? maxDistance;
        if (original is { } hit && _cover.PassesOverCover(hit.HitEntity, shot, shooter, hit.Distance, target, direction))
        {
            var ray = new CollisionRay(from.Position, direction, (int) Content.Shared.Physics.CollisionGroup.Opaque);
            original = _physics.IntersectRay(from.MapId, ray, maxDistance, ignored, false)
                .FirstOrNull(candidate => candidate.Distance > hit.Distance &&
                    (candidate.HitEntity == target || CompOrNull<RequireProjectileTargetComponent>(candidate.HitEntity)?.Active != true) &&
                    !_cover.PassesOverCover(candidate.HitEntity, shot, shooter, candidate.Distance, target, direction));
            distance = original?.Distance ?? maxDistance;
        }

        var coverRay = new CollisionRay(from.Position, direction, (int) CollisionGroup.BulletImpassable);
        var targetWasHit = target is { } intended && original is { } initial && initial.HitEntity == intended;
        foreach (var cover in _physics.IntersectRay(from.MapId, coverRay, distance, ignored, false))
        {
            if (cover.Distance <= 0 || cover.Distance >= distance)
                continue;

            if (_cover.IsShotStopped(cover.HitEntity, shot, shooter, cover.Distance, target, direction))
            {
                original = cover;
                distance = cover.Distance;
            }
        }

        if (target is not { } aimed || !targetWasHit ||
            direction.LengthSquared() <= 0f)
            return original;

        var normal = Vector2.Normalize(direction);
        foreach (var shelter in _cover.GetShelters(aimed, normal))
        {
            var along = Vector2.Dot(_transform.GetWorldPosition(shelter) - from.Position, normal);
            if (along <= 0f || along >= distance || !_cover.IsShotStopped(shelter, shot, shooter, along, aimed, normal))
                continue;

            distance = along;
            original = new RayCastResults(along, from.Position + normal * along, shelter);
        }

        return original;
    }
}
