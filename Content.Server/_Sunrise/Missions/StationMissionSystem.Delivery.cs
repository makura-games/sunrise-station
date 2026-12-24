using Content.Server._Sunrise.Missions.Components;
using Content.Shared.Physics;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;

namespace Content.Server._Sunrise.Missions;

public sealed partial class StationMissionSystem
{
    // Доставка на станцию наград, которые можно потрогать.

    private static readonly Vector2i[] Neighbours = { Vector2i.Down, Vector2i.Left, Vector2i.Right, Vector2i.Up };

    /// <summary>
    /// Находит место для груза: свободный паллет станции, а если такого нет - пол рядом с доской миссий.
    /// </summary>
    public bool TryGetDeliveryPoint(EntityUid station, out EntityCoordinates point)
    {
        if (_cargo.TryGetFreePallet(station, out point))
            return true;

        var consoles = EntityQueryEnumerator<StationMissionConsoleComponent, TransformComponent>();
        while (consoles.MoveNext(out _, out _, out var xform))
        {
            if (IsOnStation(xform, station) && TryGetFloorNear(xform, out point))
                return true;
        }

        point = default;
        return false;
    }

    private bool TryGetFloorNear(TransformComponent xform, out EntityCoordinates point)
    {
        point = default;
        if (xform.GridUid is not { } gridUid || !TryComp<MapGridComponent>(gridUid, out var grid))
            return false;

        var origin = _map.TileIndicesFor(gridUid, grid, xform.Coordinates);
        foreach (var offset in Neighbours)
        {
            if (!_map.TryGetTileRef(gridUid, grid, origin + offset, out var tile)
                || tile.Tile.IsEmpty
                || _turf.IsTileBlocked(tile, CollisionGroup.MobMask))
            {
                continue;
            }

            point = _map.GridTileToLocal(gridUid, grid, tile.GridIndices);
            return true;
        }

        return false;
    }
}
