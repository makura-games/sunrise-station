using Content.Shared.Maps;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._Sunrise.ClockworkCult;

internal static class ClockworkTestSetup
{
    /// <summary>
    /// Заполняет квадрат тестовой карты обшивкой вокруг заданных координат.
    /// </summary>
    public static void EnsureFloor(SharedMapSystem maps, ITileDefinitionManager tiles,
        Entity<MapGridComponent> grid, EntityCoordinates center, int radius, string floorId = "Plating")
    {
        var tile = new Tile(tiles[floorId].TileId);
        var origin = maps.CoordinatesToTile(grid.Owner, grid.Comp, center);
        for (var x = -radius; x <= radius; x++)
        {
            for (var y = -radius; y <= radius; y++)
            {
                maps.SetTile(grid.Owner, grid.Comp, origin + new Vector2i(x, y), tile);
            }
        }
    }
}
