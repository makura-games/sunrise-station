#nullable enable
using Content.IntegrationTests.Fixtures.Attributes;
using Content.IntegrationTests.Tests.Interaction;
using Content.Server._Sunrise.Planets;
using Content.Server._Sunrise.Planets.Components;
using Content.Server.Parallax;
using Content.Shared._Sunrise.Planets;
using Content.Shared.Light.Components;
using Content.Shared.Light.EntitySystems;
using Content.Shared.Maps;
using Content.Shared.Parallax.Biomes;
using Content.Shared.RCD;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Sunrise.Planets;

/// <summary>
/// Строительство на планете: что продолжает корпус станции, что ложится на землю и что происходит с самой землёй.
/// </summary>
/// <remarks>
/// Корпус стоит ровно в начале карты, поэтому номера клеток корпуса и земли под ним совпадают.
/// Сначала в нём две клетки, (0, 0) и (1, 0), на первой стоит игрок.
/// </remarks>
[TestOf(typeof(PlanetGridSystem))]
public sealed class PlanetBuildingTest : InteractionTest
{
    private const string FlatBiome = "SunrisePlanetBuildingTestFlat";
    private const string LavaBiome = "SunrisePlanetBuildingTestLava";
    private static readonly EntProtoId Rcd = "RCD";
    private static readonly ProtoId<RCDPrototype> RcdPlating = "Plating";
    private static readonly ProtoId<RCDPrototype> RcdWall = "WallSolid";

    private const string Basalt = "FloorBasalt";
    private const string Catwalk = "Catwalk";
    private const string Nothing = ContentTileDefinition.SpaceID;
    private const string Rock = "WallRock";

    private static readonly Vector2i Hole = new(4, 4);

    [TestPrototypes]
    private const string Prototypes = @"
- type: biomeTemplate
  id: SunrisePlanetBuildingTestFlat
  layers:
  - !type:BiomeTileLayer
    threshold: -1
    tile: FloorBasalt

- type: biomeTemplate
  id: SunrisePlanetBuildingTestLava
  layers:
  - !type:BiomeTileLayer
    threshold: -1
    tile: FloorBasalt
  - !type:BiomeEntityLayer
    threshold: -1
    allowedTiles:
    - FloorBasalt
    entities:
    - FloorLavaEntity
";

    [SidedDependency(Side.Server)] private readonly BiomeSystem _biome = default!;
    [SidedDependency(Side.Server)] private readonly PlanetGridSystem _planetGrid = default!;
    [SidedDependency(Side.Server)] private readonly SharedRoofSystem _roof = default!;
    [SidedDependency(Side.Client)] private readonly PlanetGridSystem _clientPlanetGrid = default!;

    private Entity<MapGridComponent> Hull => MapData.Grid;

    private Entity<MapGridComponent> Ground => SEntity<MapGridComponent>(MapData.MapUid);

    [Test]
    [Description("A floor tile covers the plating of the station, not the ground below it.")]
    public async Task FloorGoesOnStationPlating()
    {
        var cell = new Vector2i(1, 0);

        await CreatePlanet(FlatBiome);
        await Use(FloorItem, cell);

        AssertTiles(cell, Floor, Basalt);
    }

    [TestCase(false)]
    [TestCase(true)]
    [Description("An empty cell at the edge of the hull or inside of it goes through every stage of station floor.")]
    public async Task EmptyCellContinuesHull(bool enclosed)
    {
        var cell = new Vector2i(1, 1);

        if (enclosed)
        {
            await AddHull(
                new Vector2i(2, 0),
                new Vector2i(2, 1),
                new Vector2i(2, 2),
                new Vector2i(1, 2),
                new Vector2i(0, 2),
                new Vector2i(0, 1));
        }

        await CreatePlanet(FlatBiome);

        await Use(Rod, cell);
        AssertTiles(cell, Lattice, Basalt);

        await Use(FloorItem, cell);
        AssertTiles(cell, Plating, Basalt);

        await Use(FloorItem, cell);
        AssertTiles(cell, Floor, Basalt);
    }

    [Test]
    [Description("Away from the hull a floor tile lies on the ground and gives the same ground back when pried off.")]
    public async Task FloorInTheOpenKeepsGroundBelow()
    {
        var cell = new Vector2i(0, 2);

        await CreatePlanet(FlatBiome);
        await MovePlayer(new Vector2i(0, 1));

        await Use(FloorItem, cell);
        AssertTiles(cell, Nothing, Floor);

        await Use(Pry, cell);
        AssertTiles(cell, Nothing, Basalt);
    }

    [Test]
    [Description("The hull does not grow into a rock, and grows as soon as the rock is gone.")]
    public async Task RockStopsHull()
    {
        var cell = new Vector2i(0, 1);

        await CreatePlanet(FlatBiome);
        var rock = await Spawn(Rock, GetClickCoords(cell));

        Target = rock;
        await Use(Rod, cell);
        AssertTiles(cell, Nothing, Basalt);
        Assert.That(HandSys.GetActiveItem((SPlayer, Hands)), Is.Not.Null, "The rod must not be spent.");

        Target = null;
        await Delete(rock);
        await Interact();
        AssertTiles(cell, Lattice, Basalt);
    }

    [Test]
    [Description("The hull does not grow right up to another grid, just like in space.")]
    public async Task NeighbourGridStopsHull()
    {
        var cell = new Vector2i(0, 1);

        await CreatePlanet(FlatBiome);
        var neighbour = await CreateGrid(new Vector2i(0, 2));

        await Use(Rod, cell);
        AssertTiles(cell, Nothing, Basalt);

        await Delete(neighbour);
        await Interact();
        AssertTiles(cell, Lattice, Basalt);
    }

    [Test]
    [Description("The RCD continues the hull with plating, but leaves a wall on the ground where it was aimed.")]
    public async Task RcdContinuesHullOnlyWithTiles()
    {
        var tileCell = new Vector2i(0, 1);
        var wallCell = new Vector2i(1, 1);

        await CreatePlanet(FlatBiome);
        var rcd = await PlaceInHands(Rcd);

        await SetRcdMode(rcd, RcdPlating);
        await Interact(null, GetClickCoords(tileCell));
        AssertTiles(tileCell, PlatingRCD, Basalt);

        await SetRcdMode(rcd, RcdWall);
        await Interact(null, GetClickCoords(wallCell));
        AssertTiles(wallCell, Nothing, Basalt);
        Assert.That(HasAnchored(wallCell), Is.True, "The wall must stand on the ground.");
    }

    [Test]
    [Description("A catwalk can be laid on bare ground.")]
    public async Task CatwalkGoesOnGround()
    {
        await CreatePlanet(FlatBiome);
        TargetCoords = GetClickCoords(new Vector2i(0, 1));

        await StartConstruction(Catwalk);
        await InteractUsing(Rod, 2);

        AssertPrototype(Catwalk);
        Assert.That(Xform(Target!.Value).GridUid, Is.EqualTo(MapData.MapUid));
    }

    [Test]
    [Description("The client and the server choose the same grid for a tile. Between two hulls the older one wins.")]
    public async Task ClientChoosesSameGridAsServer()
    {
        await CreatePlanet(FlatBiome);
        var neighbour = await CreateGrid(new Vector2i(0, 2));
        var ground = MapData.MapUid;

        var expected = new (Vector2i Cell, EntityUid Grid)[]
        {
            (new Vector2i(1, 0), Hull), // сам корпус
            (new Vector2i(1, 1), Hull), // вплотную к корпусу
            (new Vector2i(0, 1), Hull), // между корпусом и соседом
            (new Vector2i(0, 3), neighbour), // вплотную к соседу
            (new Vector2i(2, 1), ground), // угол корпуса: тайл откололся бы от него
            (new Vector2i(6, 6), ground), // вдали от обоих
        };

        foreach (var (cell, grid) in expected)
        {
            var click = FromServer(MapSystem.GridTileToLocal(Ground, Ground.Comp, cell));
            var onServer = NetCoordinates.Invalid;
            var onClient = NetCoordinates.Invalid;

            await Server.WaitPost(() => onServer = FromServer(_planetGrid.RetargetToAdjacentGrid(ToServer(click))));
            await Client.WaitPost(() =>
                onClient = FromClient(_clientPlanetGrid.RetargetToAdjacentGrid(ToClient(click))));

            using (Assert.EnterMultipleScope())
            {
                Assert.That(onServer.NetEntity, Is.EqualTo(FromServer(grid)), $"Wrong grid for {cell}.");
                Assert.That(onClient, Is.EqualTo(onServer), $"The client disagrees about {cell}.");
            }
        }
    }

    [Test]
    [TestOf(typeof(PlanetGroundSystem))]
    [Description("A hole in the ground closes by itself, but not at once. The new ground lies under the open sky.")]
    public async Task HoleClosesAfterDelay()
    {
        await CreatePlanet(FlatBiome);
        await Server.WaitPost(() => _roof.SetRoof(MapData.MapUid, Hole, true));
        await DigHole();

        await RunSeconds(0.5f);
        AssertTiles(Hole, Nothing, Nothing);

        await RunSeconds(1f);
        AssertTiles(Hole, Nothing, Basalt);

        await Server.WaitAssertion(() =>
        {
            var roof = SComp<RoofComponent>(MapData.MapUid);
            Assert.That(
                _roof.IsRooved((Ground.Owner, Ground.Comp, roof), Hole),
                Is.False,
                "The roof must go with the old floor.");
        });
    }

    [Test]
    [TestOf(typeof(PlanetGroundSystem))]
    [Description("Ground that unloads is not a hole, and a real hole waits until its ground is loaded again.")]
    public async Task HoleWaitsForGroundToLoad()
    {
        var whole = Hole + Vector2i.Right;

        await CreatePlanet(FlatBiome);
        await DigHole();
        await MovePlayer(new Vector2i(200, 200));
        await RunSeconds(2);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(GetTile(Ground, whole), Is.EqualTo(Nothing), "This ground must be unloaded by now.");
            Assert.That(SComp<PlanetGroundComponent>(MapData.MapUid).Holes, Is.EquivalentTo(new[] { Hole }));
        }

        await MovePlayer(Vector2i.Zero);
        await RunSeconds(2);

        AssertTiles(Hole, Nothing, Basalt);
        AssertTiles(whole, Nothing, Basalt);
    }

    [Test]
    [TestOf(typeof(PlanetGroundSystem))]
    [Description("Lava disappears from under a new piece of the hull, but not from around it.")]
    public async Task NewHullClearsGroundBelow()
    {
        var covered = new Vector2i(0, 2);
        var open = new Vector2i(0, 3);

        await CreatePlanet(LavaBiome);
        Assert.That(HasAnchored(covered), Is.True, "There must be lava to clear.");

        await AddHull(new Vector2i(0, 1), covered);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(HasAnchored(covered), Is.False);
            Assert.That(HasAnchored(open), Is.True);
        }
    }

    private async Task CreatePlanet(ProtoId<BiomeTemplatePrototype> biome)
    {
        await Server.WaitPost(() => _biome.EnsurePlanet(MapData.MapUid, ProtoMan.Index(biome)));
        await RunTicks(10);
    }

    private async Task AddHull(params Vector2i[] cells)
    {
        await Server.WaitPost(() =>
        {
            foreach (var cell in cells)
            {
                MapSystem.SetTile(Hull, cell, new Tile(TileMan[Plating].TileId));
            }
        });
        await RunTicks(5);
    }

    private async Task<EntityUid> CreateGrid(Vector2i cell)
    {
        var uid = EntityUid.Invalid;

        await Server.WaitPost(() =>
        {
            var grid = MapSystem.CreateGridEntity(MapData.MapUid);
            Transform.SetCoordinates(grid, new EntityCoordinates(MapData.MapUid, cell));
            MapSystem.SetTile(grid, Vector2i.Zero, new Tile(TileMan[Plating].TileId));
            uid = grid;
        });
        await RunTicks(5);

        return uid;
    }

    /// <summary>
    /// Убирает землю в клетке <see cref="Hole"/>. Дыры на этой карте затягиваются через секунду.
    /// </summary>
    private async Task DigHole()
    {
        await Server.WaitPost(() =>
        {
            SEntMan.EnsureComponent<PlanetGroundComponent>(MapData.MapUid).RestoreDelay = TimeSpan.FromSeconds(1);
            MapSystem.SetTile(Ground, Hole, Tile.Empty);
        });
    }

    private async Task MovePlayer(Vector2i cell)
    {
        await Server.WaitPost(() =>
            Transform.SetCoordinates(SPlayer, MapSystem.GridTileToLocal(Ground, Ground.Comp, cell)));
        await RunTicks(5);
    }

    private async Task Use(string item, Vector2i cell)
    {
        TargetCoords = GetClickCoords(cell);
        await InteractUsing(item);
    }

    private async Task SetRcdMode(NetEntity rcd, ProtoId<RCDPrototype> mode)
    {
        await UseInHand();
        await RunTicks(3);
        await SendBui(RcdUiKey.Key, new RCDSystemMessage(mode), rcd);
        await CloseBui(RcdUiKey.Key, rcd);
    }

    /// <summary>
    /// Координаты щелчка по клетке. Как и у клиента, они считаются от сетки под курсором.
    /// </summary>
    private NetCoordinates GetClickCoords(Vector2i cell)
    {
        var grid = GetTile(Hull, cell) == Nothing ? Ground : Hull;
        return FromServer(MapSystem.GridTileToLocal(grid, grid.Comp, cell));
    }

    private void AssertTiles(Vector2i cell, string hullTile, string groundTile)
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(GetTile(Hull, cell), Is.EqualTo(hullTile), $"Wrong hull tile at {cell}.");
            Assert.That(GetTile(Ground, cell), Is.EqualTo(groundTile), $"Wrong ground at {cell}.");
        }
    }

    private string GetTile(Entity<MapGridComponent> grid, Vector2i cell)
    {
        return TileMan[MapSystem.GetTileRef(grid, cell).Tile.TypeId].ID;
    }

    private bool HasAnchored(Vector2i groundCell)
    {
        return MapSystem.GetAnchoredEntities(Ground, groundCell).MoveNext(out _);
    }
}
