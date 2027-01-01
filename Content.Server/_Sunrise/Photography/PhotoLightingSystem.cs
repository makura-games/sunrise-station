using Robust.Shared.ComponentTrees;
using Robust.Server.GameObjects;
using System.Linq;
using System.Numerics;
using Content.Shared._Sunrise.Photography;
using Robust.Shared.Map;

namespace Content.Server._Sunrise.Photography;

public sealed partial class PhotoLightingSystem : EntitySystem
{
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private PhotoVisibilitySystem _visibility = default!;
    [Dependency] private SharedPointLightSystem _pointLights = default!;
    [Dependency] private SharedLightTreeSystem _lights = default!;
    [Dependency] private OccluderSystem _occluders = default!;

    internal bool Prepare(EntityUid map, bool lighting)
    {
        if (lighting && (!_lights.IsAvailable || !HasComp<LightTreeComponent>(map)))
            return false;

        _occluders.UpdateTreePositions();
        return true;
    }

    internal void EnableFlash(EntityUid source, bool stationCamera)
    {
        var light = _pointLights.EnsureLight(source);
        _pointLights.SetRadius(source, stationCamera ? 10f : 4f, light);
        _pointLights.SetEnergy(source, stationCamera ? 5f : 2f, light);
        _pointLights.SetCastShadows(source, true, light);
        _pointLights.SetEnabled(source, true, light);
        _lights.UpdateTreePositions();
    }

    internal void RemoveFlash(EntityUid source)
    {
        _pointLights.SetEnabled(source, false);
        _lights.UpdateTreePositions();
        Del(source);
    }

    internal bool TryCollect(MapCoordinates origin, PhotoCamera camera, bool lighting, List<SceneLayer> layers, int limit)
    {
        var captured = layers.Select(entry => entry.Uid).ToHashSet();
        var world = camera.Bounds(PhotoSnapshot.Side).CalcBoundingBox();
        // Препятствия между фотографом и кадром нужны для FOV даже вне радиуса источников света.
        var mapId = origin.MapId;
        var shadowBounds = world.Union(new Box2(origin.Position, origin.Position));
        bool Include(EntityUid uid)
        {
            if (!captured.Add(uid))
                return true;

            var local = camera.Local(_transform.GetWorldPosition(uid)) + new Vector2(PhotoSnapshot.HalfSide);
            var angle = _transform.GetWorldRotation(uid) - camera.Angle;
            // За рамкой оставляем только геометрию света и тени, без прототипа или внешности.
            layers.Add(new SceneLayer(new PhotoLayer(local,
                Rotation: (float) angle.Theta), uid, false));
            return layers.Count <= limit;
        }

        if (lighting)
        {
            bool ReachesFrame(Vector2 point, EntityUid lamp)
            {
                if (Vector2.DistanceSquared(point, camera.Center) > PhotoAim.MaxDistance * PhotoAim.MaxDistance)
                    return false;

                var target = new MapCoordinates(point, mapId);
                bool VisibleFrom(Vector2 offset) =>
                    _visibility.InSight(new MapCoordinates(camera.World(offset), mapId), target, lamp, PhotoAim.MaxDistance + PhotoSnapshot.Side);

                // Преграда в центре не исключает свет на краях кадра.
                const float edge = (PhotoSnapshot.Side - 1) / 2f;
                return VisibleFrom(Vector2.Zero) || VisibleFrom(new Vector2(edge, edge)) ||
                       VisibleFrom(new Vector2(-edge, edge)) || VisibleFrom(new Vector2(edge, -edge)) ||
                       VisibleFrom(new Vector2(-edge, -edge));
            }

            foreach (var entry in _lights.QueryAabb(mapId, world, false))
            {
                var light = entry.Component;
                if (!light.Enabled || light.ContainerOccluded)
                    continue;

                var point = _transform.GetWorldPosition(entry.Uid) + _transform.GetWorldRotation(entry.Uid).RotateVec(light.Offset);
                if ((point - Vector2.Clamp(point, world.BottomLeft, world.TopRight)).LengthSquared() > light.Radius * light.Radius)
                    continue;
                // Лампа может освещать кадр из-за угла или за пределами дальности фотографа.
                if (!world.Contains(point) && !ReachesFrame(point, entry.Uid))
                    continue;

                if (!Include(entry.Uid))
                    return false;
                if (light.CastShadows)
                    shadowBounds = shadowBounds.Union(new Box2(point, point));
            }
        }

        foreach (var entry in _occluders.QueryAabb(mapId, shadowBounds, false))
        {
            if (entry.Component.Enabled && !Include(entry.Uid))
                return false;
        }
        return true;
    }
}
