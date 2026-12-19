using System.Numerics;
using Content.Shared.Administration.Logs;
using Content.Shared.Damage.Components;
using Content.Shared.Database;
using Content.Shared.Vehicle.Components;
using Content.Shared.Weapons.Hitscan.Components;
using Content.Shared.Weapons.Hitscan.Events;
using Content.Shared.Weapons.Ranged.Systems;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Player;
using Robust.Shared.Utility;

namespace Content.Shared.Weapons.Hitscan.Systems;

public sealed partial class HitscanBasicRaycastSystem : EntitySystem
{
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private ISharedAdminLogManager _log = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    [Dependency] private EntityQuery<HitscanBasicVisualsComponent> _visualsQuery = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<HitscanBasicRaycastComponent, HitscanTraceEvent>(OnHitscanFired);
    }

    private void OnHitscanFired(Entity<HitscanBasicRaycastComponent> ent, ref HitscanTraceEvent args)
    {
        var shooter = args.Shooter ?? args.Gun;
        // Sunrise edit start - исключаем стрелка и его мех через статический предикат и учитываем исчерпанную дальность
        var maxDistance = args.SegmentDistance ?? args.DistanceLimit ?? ent.Comp.MaxDistance;
        if (maxDistance <= 0f)
            return;

        EntityUid? vehicle = TryComp<VehicleOperatorComponent>(shooter, out var vehicleOperator)
            ? vehicleOperator.Vehicle
            : null;
        var mapCords = _transform.ToMapCoordinates(args.FromCoordinates);
        var ray = new CollisionRay(mapCords.Position, args.ShotDirection, (int) ent.Comp.CollisionMask);
        var rayCastResults = _physics.IntersectRayWithPredicate(
            mapCords.MapId,
            ray,
            (shooter, vehicle),
            static (EntityUid uid, (EntityUid Shooter, EntityUid? Vehicle) ignored) => uid == ignored.Shooter || uid == ignored.Vehicle,
            maxDistance,
            false);
        // Sunrise edit end

        var target = args.Target;
        // If you are in a container, use the raycast result
        // Otherwise:
        //  1.) Hit the first entity that you targeted.
        //  2.) Hit the first entity that doesn't require you to aim at it specifically to be hit.
        var result = _container.IsEntityOrParentInContainer(shooter)
            ? rayCastResults.FirstOrNull()
            : rayCastResults.FirstOrNull(hit => hit.HitEntity == target
                                                || CompOrNull<RequireProjectileTargetComponent>(hit.HitEntity)?.Active != true);

        // Sunrise added start - учитываем невысокие укрытия при попадании луча
        if (!_container.IsEntityOrParentInContainer(shooter))
            result = FindCoverHit(ent.Owner, shooter, vehicle ?? shooter, target, mapCords, args.ShotDirection, result, maxDistance);
        // Sunrise added end

        // Sunrise edit start - проверяем отрезок импульса и перехватываем луч в полях замедления
        var distanceTried = result?.Distance ?? maxDistance;
        if (StopHitscanForTimeDilation(ent.Owner, ref args, maxDistance, distanceTried, result.HasValue))
            return;
        // Sunrise edit end

        // Do visuals without an event. They should always happen and putting it on the attempt event is weird!
        // If more stuff gets added here, it should probably be turned into an event.
        FireEffects(args.FromCoordinates, distanceTried, args.ShotDirection.ToAngle(), ent.Owner);

        // Admin logging
        if (result?.HitEntity != null)
        {
            _log.Add(LogType.HitScanHit,
                $"{ToPrettyString(shooter):user} hit {ToPrettyString(result.Value.HitEntity):target}"
                + $" using {ToPrettyString(args.Gun):entity}.");
        }

        var data = new HitscanRaycastFiredData
        {
            ShotDirection = args.ShotDirection,
            Gun = args.Gun,
            Hitscan = ent.Owner,
            Shooter = args.Shooter,
            HitEntity = result?.HitEntity,
            // Sunrise added start - вычитаем путь до отражения
            RemainingRange = args.DistanceLimit is { } limit ? MathF.Max(0f, limit - distanceTried) : null,
            // Sunrise added end
            HitPosition = result?.HitPos, // Sunrise added - частицам попадания нужна точка, в которую пришёл луч
        };

        var attemptEvent = new AttemptHitscanRaycastFiredEvent { Data = data };
        RaiseLocalEvent(ent, ref attemptEvent);

        if (attemptEvent.Cancelled)
            return;

        var hitEvent = new HitscanRaycastFiredEvent { Data = data };
        RaiseLocalEvent(ent, ref hitEvent);

        if (data.HitEntity != null)
        {
            var strikeEvent = new HitscanRaycastStrikeEvent { Data = data };
            RaiseLocalEvent(data.HitEntity.Value, ref strikeEvent);
        }
    }

    // Sunrise edit start - визуал перехвата
    /// <summary>
    /// Create visual effects for the fired hitscan weapon.
    /// </summary>
    /// <param name="fromCoordinates">Location to start the effect.</param>
    /// <param name="distance">Distance of the hitscan shot.</param>
    /// <param name="shotAngle">Angle of the shot.</param>
    /// <param name="hitscanUid">The hitscan entity itself.</param>
    /// <param name="beamOnly">Рисовать только участок луча до границы поля.</param>
    private void FireEffects(EntityCoordinates fromCoordinates, float distance, Angle shotAngle, EntityUid hitscanUid, bool beamOnly = false)
    // Sunrise edit end
    {
        if (distance == 0 || !_visualsQuery.TryComp(hitscanUid, out var vizComp))
            return;

        // Sunrise edit start - update sprites tuple type to include Color? and Vector2?
        var sprites = new List<(NetCoordinates coordinates, Angle angle, SpriteSpecifier sprite, float scale, Color? Color, Vector2? Scale)>();
        // Sunrise edit end
        var fromXform = Transform(fromCoordinates.EntityId);

        // We'll get the effects relative to the grid / map of the firer
        // Look you could probably optimise this a bit with redundant transforms at this point.

        var gridUid = fromXform.GridUid;
        if (gridUid != fromCoordinates.EntityId && TryComp(gridUid, out TransformComponent? gridXform))
        {
            var (_, gridRot, gridInvMatrix) = _transform.GetWorldPositionRotationInvMatrix(gridXform);
            var map = _transform.ToMapCoordinates(fromCoordinates);
            fromCoordinates = new EntityCoordinates(gridUid.Value, Vector2.Transform(map.Position, gridInvMatrix));
            shotAngle -= gridRot;
        }
        else
        {
            shotAngle -= _transform.GetWorldRotation(fromXform);
        }

        // Sunrise edit start - custom bullet visuals with color and scale
        var travelSprite = vizComp.TravelFlash;
        Color? color = null;
        Vector2? scale = null;

        if (vizComp.Bullet != null)
        {
            travelSprite = vizComp.Bullet.Sprite;
            color = vizComp.Bullet.SpriteColor;
            scale = vizComp.Bullet.SpriteScale;
        }
        // Sunrise edit end

        // Sunrise added start - перехваченный луч заканчивается точно на границе поля
        if (beamOnly)
        {
            if (travelSprite != null)
            {
                var coords = fromCoordinates.Offset(shotAngle.ToVec() * (distance / 2f));
                sprites.Add((GetNetCoordinates(coords), shotAngle, travelSprite, distance, color, scale));
            }
        }
        else if (distance >= 1f)
        // Sunrise added end
        {
            if (vizComp.MuzzleFlash != null)
            {
                var coords = fromCoordinates.Offset(shotAngle.ToVec().Normalized() / 2);
                var netCoords = GetNetCoordinates(coords);

                // Sunrise edit start - pass custom color and scale
                sprites.Add((netCoords, shotAngle, vizComp.MuzzleFlash, 1f, color, scale));
                // Sunrise edit end
            }

            if (travelSprite != null)
            {
                var coords = fromCoordinates.Offset(shotAngle.ToVec() * (distance + 0.5f) / 2);
                var netCoords = GetNetCoordinates(coords);

                // Sunrise edit start - pass custom color and scale
                sprites.Add((netCoords, shotAngle, travelSprite, distance - 1.5f, color, scale));
                // Sunrise edit end
            }
        }

        if (!beamOnly && vizComp.ImpactFlash != null) // Sunrise edit - на границе поля попадания нет
        {
            var coords = fromCoordinates.Offset(shotAngle.ToVec() * distance);
            var netCoords = GetNetCoordinates(coords);

            // Sunrise edit start - pass custom color and scale
            sprites.Add((netCoords, shotAngle.FlipPositive(), vizComp.ImpactFlash, 1f, color, scale));
            // Sunrise edit end
        }

        if (sprites.Count > 0)
        {
            RaiseNetworkEvent(new SharedGunSystem.HitscanEvent
            {
                Sprites = sprites,
            }, Filter.Pvs(fromCoordinates, entityMan: EntityManager));
        }
    }
}
