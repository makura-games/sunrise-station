using System.Numerics;
using Content.Shared.Doors.Components;
using Content.Shared.Verbs;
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
    [Dependency] private EntityQuery<MapGridComponent> _gridQuery = default!;

    private const float Tolerance = 0.0001f;
    private readonly Dictionary<(EntityUid Grid, Vector2i Tile), (int Start, int End)> _wallRanges = new();
    private readonly List<MenuWall> _menuWalls = new();

    private readonly record struct MenuWall(
        int Depth,
        Box2Rotated Bounds,
        Matrix3x2 Inverse,
        OccluderComponent Occluder);

    internal void FilterOccludedWallTileEntities(
        List<EntityUid> entities,
        MenuVisibility visibility,
        Action<EntityUid>? onRemoved = null)
    {
        if ((visibility & (MenuVisibility.NoFov | MenuVisibility.Invisible)) != 0)
            return;

        // Геометрия действительна только для текущего прохода, дверь может закрыться между кадрами.
        for (var i = entities.Count - 1; i >= 0; i--)
        {
            var uid = entities[i];
            if (!IsCoveredByWall(uid))
                continue;

            entities.RemoveSwap(i);
            onRemoved?.Invoke(uid);
        }

        _wallRanges.Clear();
        _menuWalls.Clear();
    }

    private bool IsCoveredByWall(EntityUid uid)
    {
        if (_wallMountQuery.HasComponent(uid) || IsBlockingWall(uid) ||
            !_spriteQuery.TryComp(uid, out var sprite) ||
            !_xformQuery.TryComp(uid, out var xform) || xform.GridUid is not { } gridUid ||
            !_gridQuery.TryComp(gridUid, out var grid))
            return false;

        // Область поиска меню может захватывать несколько тайлов и гридов.
        var tile = _map.CoordinatesToTile(gridUid, grid, xform.Coordinates);
        if (!_wallRanges.TryGetValue((gridUid, tile), out var range))
        {
            var start = _menuWalls.Count;
            foreach (var wall in _map.GetAnchoredEntities((gridUid, grid), tile))
            {
                if (!IsBlockingWall(wall) || !_spriteQuery.TryComp(wall, out var wallSprite) ||
                    !wallSprite.Visible || wallSprite.ContainerOccluded)
                    continue;

                var (pos, rot, inverse) = _transform.GetWorldPositionRotationInvMatrix(wall);
                var box = _sprite.CalculateBounds((wall, wallSprite), pos, rot, _eyeManager.CurrentEye.Rotation);
                box.Box = box.Box.Enlarged(Tolerance);
                _menuWalls.Add(new MenuWall(wallSprite.DrawDepth, box, inverse, _occluderQuery.Comp(wall)));
            }

            range = (start, _menuWalls.Count);
            _wallRanges.Add((gridUid, tile), range);
        }

        if (range.Start == range.End)
            return false;

        var (position, rotation) = _transform.GetWorldPositionRotation(xform);
        var bounds = _sprite.CalculateBounds((uid, sprite), position, rotation, _eyeManager.CurrentEye.Rotation);
        for (var i = range.Start; i < range.End; i++)
        {
            var wall = _menuWalls[i];
            if (wall.Depth > sprite.DrawDepth &&
                CoversPoint(wall, bounds.BottomLeft) && CoversPoint(wall, bounds.TopLeft) &&
                CoversPoint(wall, bounds.TopRight) && CoversPoint(wall, bounds.BottomRight))
                return true;
        }

        return false;
    }

    private static bool CoversPoint(in MenuWall wall, Vector2 point)
    {
        return wall.Bounds.Contains(point) &&
               IsInsideConvexPolygon(wall.Occluder.Polygon, Vector2.Transform(point, wall.Inverse));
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
            if (MathF.Abs(cross) <= Tolerance)
                continue;

            var currentSide = cross > 0;
            if (side.HasValue && side.Value != currentSide)
                return false;

            side = currentSide;
        }

        return side.HasValue;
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
