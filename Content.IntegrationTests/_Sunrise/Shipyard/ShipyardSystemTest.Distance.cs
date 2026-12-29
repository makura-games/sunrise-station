using System.Numerics;
using Content.Server._Sunrise.Shipyard;
using Content.Server.Station.Systems;
using Content.Shared._Sunrise.Shipyard.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests._Sunrise.Shipyard;

public sealed partial class ShipyardSystemTest
{
    [TestCase(0)]
    [TestCase(90)]
    public async Task SaleUsesStationEdgeAndIgnoresPurchasedGrids(int rotation)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entities = server.ResolveDependency<IEntityManager>();
        var maps = entities.System<SharedMapSystem>();
        var stationSystem = entities.System<StationSystem>();
        var transform = entities.System<SharedTransformSystem>();
        var shipyard = entities.System<ShipyardSystem>();
        EntityUid console = default;
        EntityUid actor = default;
        EntityUid shuttle = default;

        await server.WaitPost(() =>
        {
            var station = entities.SpawnEntity("SunriseShipyardTestStation", MapCoordinates.Nullspace);
            stationSystem.AddGridToStation(station, map.Grid);
            maps.SetTile(map.Grid, new Vector2i(400, 0), new Tile(1));
            transform.SetWorldRotation(map.Grid, Angle.FromDegrees(rotation));
            console = entities.SpawnEntity("SunriseShipyardTestConsole", map.GridCoords);
            actor = entities.SpawnEntity("MobHuman", map.GridCoords);
            shuttle = entities.SpawnEntity(null, map.GridCoords);
            var component = entities.GetComponent<ShipyardConsoleComponent>(console);
            component.CurrentShuttle = shuttle;
            component.MaxSellDistance = 300;
            var otherGrid = maps.CreateGridEntity(map.MapId);
            maps.SetTile(otherGrid, new Vector2i(1000, 1000), new Tile(1));
            stationSystem.AddGridToStation(station, otherGrid);
            var otherConsole = entities.SpawnEntity("SunriseShipyardTestConsole", map.GridCoords);
            entities.GetComponent<ShipyardConsoleComponent>(otherConsole).CurrentShuttle = otherGrid.Owner;
            var matrix = transform.GetWorldMatrix(entities.GetComponent<TransformComponent>(map.Grid));
            transform.SetWorldPosition(otherGrid, Vector2.Transform(new Vector2(map.Grid.Comp.LocalAABB.Right + 301, 0), matrix));
            transform.SetWorldPosition(shuttle, Vector2.Transform(new Vector2(400, 0), matrix));
        });
        await server.WaitAssertion(() =>
        {
            Assert.That(shipyard.CanSell((console, null), actor, out var reason), Is.True);
            Assert.That(reason, Is.Null);
        });
        await server.WaitPost(() =>
        {
            var matrix = transform.GetWorldMatrix(entities.GetComponent<TransformComponent>(map.Grid));
            transform.SetWorldPosition(shuttle, Vector2.Transform(new Vector2(map.Grid.Comp.LocalAABB.Right + 301, 0), matrix));
        });
        await server.WaitAssertion(() =>
        {
            Assert.That(shipyard.CanSell((console, null), actor, out var reason), Is.False);
            Assert.That(reason, Is.EqualTo("shipyard-console-shuttle-too-far"));
        });
        await pair.CleanReturnAsync();
    }
}
