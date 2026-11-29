using Content.Shared.Maps;
using NUnit.Framework.Constraints;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;
using Robust.UnitTesting;

namespace Content.IntegrationTests.Tests._Sunrise.ClockworkCult;

internal static class ClockworkTestSetup
{
    /// <summary>
    /// Выполняет операцию в серверном потоке, возвращая результат без проверок в WaitPost.
    /// </summary>
    public static async Task<T> Post<T>(IIntegrationInstance server, Func<T> action)
    {
        T result = default!;
        await server.WaitPost(() => result = action());
        return result;
    }

    /// <summary>
    /// Отделяет результат операции от проверки, сохраняя снимок значения до следующего изменения.
    /// </summary>
    public static async Task AssertPost<T>(IIntegrationInstance server, Func<T> action, IResolveConstraint constraint, string message = "")
    {
        var result = await Post(server, action);
        await server.WaitAssertion(() => Assert.That(result, constraint, message));
    }

    /// <summary>
    /// Заполняет квадрат тестовой карты обшивкой вокруг заданных координат.
    /// </summary>
    public static void EnsureFloor(SharedMapSystem maps, ITileDefinitionManager tiles,
        Entity<MapGridComponent> grid, EntityCoordinates center, int radius, string floorId = "Plating")
    {
        var tile = new Tile(tiles[floorId].TileId);
        var origin = maps.CoordinatesToTile(grid.Owner, grid.Comp, center);
        for (var x = -radius; x <= radius; x++)
        for (var y = -radius; y <= radius; y++)
            maps.SetTile(grid.Owner, grid.Comp, origin + new Vector2i(x, y), tile);
    }
}
