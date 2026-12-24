#nullable enable
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server.Weather;
using Content.Shared.Light.Components;
using Content.Shared.Light.EntitySystems;
using Content.Shared.Maps;
using Content.Shared.Weather;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Sunrise.Weather;

/// <summary>
/// Что укрывает от погоды. По этому правилу и клиент рисует осадки, и сервер наносит урон.
/// </summary>
[TestOf(typeof(SharedWeatherSystem))]
public sealed class WeatherShelterTest : GameTest
{
    private static readonly EntProtoId Wall = "WallSolid";

    private static readonly Vector2i Cell = new(1, 0);

    [SidedDependency(Side.Server)] private readonly ITileDefinitionManager _tileDefs = default!;
    [SidedDependency(Side.Server)] private readonly SharedMapSystem _map = default!;
    [SidedDependency(Side.Server)] private readonly SharedRoofSystem _roof = default!;
    [SidedDependency(Side.Server)] private readonly WeatherSystem _weather = default!;

    public override PoolSettings PoolSettings => PsDisconnected;

    [Test]
    public async Task HullOnPlanetIsOpenOnlyAtLatticeAndHoles()
    {
        var map = await Pair.CreateTestMap();

        await Server.WaitAssertion(() =>
        {
            SEntMan.EnsureComponent<MapGridComponent>(map.MapUid);

            using (Assert.EnterMultipleScope())
            {
                foreach (var tile in new[] { "Plating", "FloorSteel", "FloorGrass", "FloorDirt", "FloorBasalt" })
                {
                    Assert.That(IsUnderOpenSky(map.Grid, tile), Is.False, tile);
                }

                Assert.That(IsUnderOpenSky(map.Grid, "Lattice"), Is.True, "Lattice");
                Assert.That(IsUnderOpenSky(map.Grid, ContentTileDefinition.SpaceID), Is.True, "Hole");
            }
        });
    }

    [Test]
    public async Task GroundIsShelteredOnlyByRoofOrWall()
    {
        var map = await Pair.CreateTestMap();

        await Server.WaitAssertion(() =>
        {
            var ground = new Entity<MapGridComponent>(
                map.MapUid,
                SEntMan.EnsureComponent<MapGridComponent>(map.MapUid));

            using (Assert.EnterMultipleScope())
            {
                // Плитка, которую игрок положил на землю, не должна работать как зонт
                foreach (var tile in new[] { "FloorBasalt", "Plating", "FloorSteel" })
                {
                    Assert.That(IsUnderOpenSky(ground, tile), Is.True, tile);
                }

                SEntMan.EnsureComponent<RoofComponent>(ground);
                _roof.SetRoof((ground, ground.Comp, null), Cell, true);
                Assert.That(IsUnderOpenSky(ground), Is.False, "Roof");

                _roof.SetRoof((ground, ground.Comp, null), Cell, false);
                Assert.That(IsUnderOpenSky(ground), Is.True, "Removed roof");

                SSpawnAtPosition(Wall, _map.GridTileToLocal(ground, ground.Comp, Cell));
                Assert.That(IsUnderOpenSky(ground), Is.False, "Wall");
            }
        });
    }

    [Test]
    public async Task GridOnMapWithoutGroundKeepsVanillaRule()
    {
        var map = await Pair.CreateTestMap();

        await Server.WaitAssertion(() =>
        {
            using (Assert.EnterMultipleScope())
            {
                Assert.That(IsUnderOpenSky(map.Grid, "FloorGrass"), Is.True, "Grass");
                Assert.That(IsUnderOpenSky(map.Grid, "FloorSteel"), Is.False, "Steel");
            }
        });
    }

    private bool IsUnderOpenSky(Entity<MapGridComponent> grid, string tile)
    {
        _map.SetTile(grid, Cell, new Tile(_tileDefs[tile].TileId));
        return IsUnderOpenSky(grid);
    }

    private bool IsUnderOpenSky(Entity<MapGridComponent> grid)
    {
        return _weather.CanWeatherAffect((grid, grid.Comp, null), _map.GetTileRef(grid, Cell));
    }
}
