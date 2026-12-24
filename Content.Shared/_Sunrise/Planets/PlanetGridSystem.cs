using System.Numerics;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;

namespace Content.Shared._Sunrise.Planets;

/// <summary>
/// Строительство у корпуса на картах, где земля сама является сеткой.
/// </summary>
public sealed partial class PlanetGridSystem : EntitySystem
{
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    [Dependency] private EntityQuery<MapComponent> _mapQuery = default!;

    /// <summary>
    /// При любом повороте корпуса достаёт до тайла, соседнего с клеткой под точкой.
    /// </summary>
    private static readonly Vector2 SearchSize = new(2.5f, 2.5f);

    private List<Entity<MapGridComponent>> _grids = new();

    /// <summary>
    /// Переносит точку на земле вплотную к корпусу на сетку этого корпуса, чтобы постройка его продолжила.
    /// Остальные точки, в том числе любые точки в космосе, возвращает без изменений.
    /// </summary>
    public EntityCoordinates RetargetToAdjacentGrid(EntityCoordinates coords)
    {
        if (!_mapQuery.HasComp(_transform.GetGrid(coords)))
            return coords;

        var position = _transform.ToMapCoordinates(coords);

        _grids.Clear();
        _map.FindGridsIntersecting(position.MapId,
            Box2.CenteredAround(position.Position, SearchSize),
            ref _grids,
            approx: true,
            includeMap: false);

        var result = coords;
        NetEntity? owner = null;

        foreach (var grid in _grids)
        {
            var cell = _map.WorldToTile(grid.Owner, grid.Comp, position.Position);
            if (!TouchesHull(grid.Comp, cell))
                continue;

            // Порядок сеток у клиента и сервера разный, поэтому из нескольких берётся самая старая.
            var netGrid = GetNetEntity(grid.Owner);
            if (owner is { } current && current.CompareTo(netGrid) < 0)
                continue;

            owner = netGrid;
            result = _map.GridTileToLocal(grid.Owner, grid.Comp, cell);
        }

        return result;
    }

    private bool TouchesHull(MapGridComponent grid, Vector2i cell)
    {
        return HasTile(grid, cell)
               || HasTile(grid, cell + Vector2i.Up)
               || HasTile(grid, cell + Vector2i.Down)
               || HasTile(grid, cell + Vector2i.Left)
               || HasTile(grid, cell + Vector2i.Right);
    }

    private bool HasTile(MapGridComponent grid, Vector2i cell)
    {
        return _map.TryGetTile(grid, cell, out var tile) && !tile.IsEmpty;
    }
}
