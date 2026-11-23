using Content.Shared.Doors.Components;
using Content.Shared.Wall;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Utility;

namespace Content.Client.Verbs;

/// <summary>
/// Sunrise partial of <see cref="VerbSystem"/>: hides entities occupying the same tile as a closed wall
/// from the right-click context menu when normal field-of-view occlusion applies.
/// </summary>
public sealed partial class VerbSystem
{
    [Dependency] private SharedMapSystem _map = default!;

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

        // Удаляем всё на тайле закрытой стены, кроме самой стены и настенных креплений (кнопок, камер, постеров).
        for (var i = entities.Count - 1; i >= 0; i--)
        {
            var ent = entities[i];
            if (!_xformQuery.TryGetComponent(ent, out var xform) || xform.GridUid != gridUid)
                continue;

            if (_map.CoordinatesToTile(gridUid, grid, xform.Coordinates) != targetTile)
                continue;

            if (IsBlockingWall(ent) || _wallMountQuery.HasComponent(ent))
                continue;

            entities.RemoveSwap(i);
        }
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
