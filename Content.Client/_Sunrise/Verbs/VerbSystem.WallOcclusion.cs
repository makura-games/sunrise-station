using System.Numerics;
using Content.Shared.Doors.Components;
using Content.Shared.Wall;
using Robust.Client.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Utility;

namespace Content.Client.Verbs;

/// <summary>
/// Часть <see cref="VerbSystem"/>: скрывает сущности на тайле закрытой стены
/// из контекстного меню при обычном ограничении видимости.
/// </summary>
public sealed partial class VerbSystem
{
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SpriteSystem _sprite = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    [Dependency] private EntityQuery<TransformComponent> _xformQuery = default!;
    [Dependency] private EntityQuery<WallComponent> _wallQuery = default!;
    [Dependency] private EntityQuery<WallMountComponent> _wallMountQuery = default!;
    [Dependency] private EntityQuery<OccluderComponent> _occluderQuery = default!;
    [Dependency] private EntityQuery<DoorComponent> _doorQuery = default!;

    private void FilterOccludedWallTileEntities(MapCoordinates targetPos, List<EntityUid> entities)
    {
        if (entities.Count <= 1 || !_map.TryFindGridAt(targetPos, out var gridUid, out var grid))
            return;

        var targetTile = _map.CoordinatesToTile(gridUid, grid, targetPos);
        var hasBlockingWall = false;

        foreach (var ent in entities)
        {
            if (IsBlockingWallOnTile(ent, gridUid, grid, targetTile))
            {
                hasBlockingWall = true;
                break;
            }
        }

        if (!hasBlockingWall)
            return;

        // Исключаем только спрайты, полностью перекрытые стеной; одного совпадения тайла недостаточно.
        for (var i = entities.Count - 1; i >= 0; i--)
        {
            var ent = entities[i];
            if (!_xformQuery.TryGetComponent(ent, out var xform) || xform.GridUid != gridUid)
                continue;

            if (_map.CoordinatesToTile(gridUid, grid, xform.Coordinates) != targetTile)
                continue;

            if (IsBlockingWall(ent) || _wallMountQuery.HasComponent(ent))
                continue;

            if (!_spriteQuery.TryComp(ent, out var sprite))
                continue;

            var (position, rotation) = _transform.GetWorldPositionRotation(xform);
            var bounds = _sprite.CalculateBounds((ent, sprite), position, rotation, _eyeManager.CurrentEye.Rotation).CalcBoundingBox();
            foreach (var wall in entities)
            {
                if (!IsBlockingWallOnTile(wall, gridUid, grid, targetTile)
                    || !_spriteQuery.TryComp(wall, out var wallSprite) || !wallSprite.Visible
                    || wallSprite.DrawDepth <= sprite.DrawDepth)
                    continue;

                var (wallPosition, wallRotation) = _transform.GetWorldPositionRotation(wall);
                var wallBounds = _sprite.CalculateBounds((wall, wallSprite), wallPosition, wallRotation,
                    _eyeManager.CurrentEye.Rotation).CalcBoundingBox();
                if (!wallBounds.Contains(bounds) || !IsCoveredByOccluder(wall, bounds))
                    continue;

                entities.RemoveSwap(i);
                break;
            }
        }
    }

    private bool IsCoveredByOccluder(EntityUid wall, Box2 worldBounds)
    {
        var polygon = _occluderQuery.Comp(wall).Polygon;
        var inverse = _transform.GetInvWorldMatrix(wall);
        // Полного покрытия мирового AABB полигоном достаточно для консервативного исключения спрайта.
        return IsInsideConvexPolygon(polygon, Vector2.Transform(worldBounds.BottomLeft, inverse))
            && IsInsideConvexPolygon(polygon, Vector2.Transform(worldBounds.TopLeft, inverse))
            && IsInsideConvexPolygon(polygon, Vector2.Transform(worldBounds.TopRight, inverse))
            && IsInsideConvexPolygon(polygon, Vector2.Transform(worldBounds.BottomRight, inverse));
    }

    private static bool IsInsideConvexPolygon(ReadOnlySpan<Vector2> polygon, Vector2 point)
    {
        if (polygon.Length < 3)
            return false;

        bool? side = null;
        for (var i = 0; i < polygon.Length; i++)
        {
            var a = polygon[i];
            var b = polygon[(i + 1) % polygon.Length];
            var cross = (b.X - a.X) * (point.Y - a.Y) - (b.Y - a.Y) * (point.X - a.X);
            if (cross == 0)
                continue;

            var currentSide = cross > 0;
            if (side.HasValue && side.Value != currentSide)
                return false;

            side = currentSide;
        }

        return side.HasValue;
    }

    private bool IsBlockingWallOnTile(EntityUid uid, EntityUid gridUid, MapGridComponent grid, Vector2i targetTile)
    {
        if (!IsBlockingWall(uid))
            return false;

        if (!_xformQuery.TryGetComponent(uid, out var xform) || xform.GridUid != gridUid)
            return false;

        return _map.CoordinatesToTile(gridUid, grid, xform.Coordinates) == targetTile;
    }

    private bool IsBlockingWall(EntityUid uid)
    {
        if (!_wallQuery.HasComponent(uid))
            return false;

        if (!_occluderQuery.TryGetComponent(uid, out var occluder) || !occluder.Enabled)
            return false;

        if (_doorQuery.TryGetComponent(uid, out var door) && door.State != DoorState.Closed)
            return false;

        return true;
    }
}
