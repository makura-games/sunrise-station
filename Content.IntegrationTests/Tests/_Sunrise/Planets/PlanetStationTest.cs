#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server._Sunrise.Movement.Carrying;
using Content.Server._Sunrise.Planets;
using Content.Server._Sunrise.Planets.Components;
using Content.Server._Sunrise.Shuttles.Components;
using Content.Server.Parallax;
using Content.Server.Shuttles.Components;
using Content.Server.Shuttles.Systems;
using Content.Server.Station.Systems;
using Content.Shared.Buckle;
using Content.Shared.CCVar;
using Content.Shared.GameTicking;
using Content.Shared.Mind;
using Content.Shared.Parallax.Biomes;
using Content.Shared.Shuttles.Components;
using Content.Shared.Shuttles.Events;
using Content.Shared.Station.Components;
using Content.Shared.Tag;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Sunrise.Planets;

/// <summary>
/// Станция на планете: чья под ней земля, как рядом встают шаттлы и что держит корпус на месте.
/// </summary>
[TestOf(typeof(PlanetStationSystem))]
public sealed class PlanetStationTest : PlanetFixture
{
    private const string Station = "SunrisePlanetStationTestStation";
    private const int PreloadRange = 8;

    private static readonly EntProtoId Airlock = "AirlockShuttle";
    private static readonly EntProtoId ShuttleConsole = "ComputerShuttle";
    private static readonly EntProtoId Human = "MobHuman";
    private static readonly EntProtoId RollerBed = "RollerBed";
    private static readonly ProtoId<TagPrototype> EvacDockTag = "DockEmergency";

    private static readonly Vector2i SouthDockCell = new(2, 0);
    private static readonly Vector2i NorthDockCell = new(2, 4);

    /// <summary>
    /// Земля под шаттлом, который пристыкован к доку станции.
    /// </summary>
    private static readonly Box2i Berth = new(11, 7, 14, 10);

    // Скалы стоят на каждой клетке, поэтому пустое место под корпусом случайностью быть не может.
    [TestPrototypes]
    private static readonly string Prototypes = $@"
- type: biomeTemplate
  id: SunrisePlanetStationTestRocks
  layers:
  - !type:BiomeTileLayer
    threshold: -1
    tile: FloorBasalt
  - !type:BiomeEntityLayer
    threshold: -1
    allowedTiles:
    - FloorBasalt
    entities:
    - WallRock

- type: planetProfile
  id: SunrisePlanetStationTest
  name: sunrise-planets-lavaland-name
  range: 0
  preloadRange: {PreloadRange}
  zones:
  - id: Rocks
    biome: SunrisePlanetStationTestRocks
  atmosphere:
    volume: 2500
  beaconsOnly: true

- type: entity
  id: {Station}
  parent: BaseStation
  components:
  - type: StationPlanet
    profile: SunrisePlanetStationTest
";

    [SidedDependency(Side.Server)] private readonly BiomeSystem _biome = default!;
    [SidedDependency(Side.Server)] private readonly CarryingSystem _carrying = default!;
    [SidedDependency(Side.Server)] private readonly SharedBuckleSystem _buckle = default!;
    [SidedDependency(Side.Server)] private readonly SharedMapSystem _map = default!;
    [SidedDependency(Side.Server)] private readonly SharedMindSystem _mind = default!;
    [SidedDependency(Side.Server)] private readonly SharedTransformSystem _transform = default!;
    [SidedDependency(Side.Server)] private readonly ShuttleSystem _shuttle = default!;
    [SidedDependency(Side.Server)] private readonly StationSystem _station = default!;

    private Entity<PlanetComponent> _planet;
    private Entity<MapGridComponent> _hull;
    private EntityUid _dock;

    private static PoolSettings PsConnected => new() { Connected = true };

    [Test]
    [PairConfig(nameof(PsConnected))]
    [RunOnSide(Side.Server)]
    [Description("The ground belongs to the station together with everyone on it, however far from the hull they are.")]
    public void GroundBelongsToStation()
    {
        CreateStation();

        var station = _planet.Comp.Station!.Value;
        var data = SComp<StationDataComponent>(station);
        var miner = SSpawnAtPosition(Human, new EntityCoordinates(_planet, 100, 100));
        Server.PlayerMan.SetAttachedEntity(ServerSession, miner);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(_station.GetOwningStation(miner), Is.EqualTo(station));
            Assert.That(_station.GetInStation(data).Recipients, Does.Contain(ServerSession));
            Assert.That(data.Grids, Does.Not.Contain(_planet.Owner), "The ground must not count as a hull.");
        }

        SDeleteNow(station);
        Assert.That(_station.GetOwningStation(miner), Is.Null);
    }

    [TestCase(true)]
    [TestCase(false)]
    [Description("The evacuation shuttle stands still on bare ground, even if the station has no dock for it.")]
    public async Task EvacShuttleSettles(bool hasDock)
    {
        await Server.WaitPost(CreateStation);
        await WaitForRocks();

        Entity<MapGridComponent> shuttle = default;
        await Server.WaitAssertion(() =>
        {
            if (!hasDock)
                SDeleteNow(_dock);

            (shuttle, _) = CreateShuttle();
            var docked = _shuttle.TrySunriseFtlDock(shuttle, SComp<ShuttleComponent>(shuttle), _hull, out _);
            Assert.That(docked, Is.EqualTo(hasDock));
        });

        // Всё, на что шаттл сел, исчезает только в конце тика
        await RunTicksSync(5);
        await Server.WaitAssertion(() => AssertSettled(shuttle));
    }

    [Test]
    [Description("The evacuation shuttle comes without a warning, so people in its place end up aboard " +
                 "and only the rest is crushed. Those who lie on a bed or are carried stay where they were.")]
    public async Task EvacShuttleSparesPeople()
    {
        Entity<MapGridComponent> shuttle = default;
        var miner = EntityUid.Invalid;
        var carried = EntityUid.Invalid;
        var patient = EntityUid.Invalid;
        var bed = EntityUid.Invalid;
        var animal = EntityUid.Invalid;

        await Server.WaitAssertion(() =>
        {
            CreateStation();

            var spot = new EntityCoordinates(_planet, Berth.Center);
            miner = SpawnPlayer(spot);
            carried = SpawnPlayer(spot);
            patient = SpawnPlayer(spot);
            bed = SSpawnAtPosition(RollerBed, spot);
            animal = SSpawnAtPosition(Human, spot);

            Assert.That(_carrying.TryStartCarry(miner, carried), Is.True);
            Assert.That(_buckle.TryBuckle(patient, null, bed), Is.True);

            (shuttle, _) = CreateShuttle();
            Assert.That(_shuttle.TrySunriseFtlDock(shuttle, SComp<ShuttleComponent>(shuttle), _hull, out _), Is.True);
        });

        await RunTicksSync(5);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(SEntMan.Deleted(animal), Is.True);
            Assert.That(GetParent(miner), Is.EqualTo(shuttle.Owner));
            Assert.That(GetParent(carried), Is.EqualTo(miner), "Carried");
            Assert.That(GetParent(bed), Is.EqualTo(shuttle.Owner));
            Assert.That(GetParent(patient), Is.EqualTo(bed), "Lying on the bed");

            foreach (var uid in new[] { miner, carried, bed, patient })
            {
                Assert.That(SEntMan.HasComponent<FTLSmashImmuneComponent>(uid), Is.False);
            }
        }
    }

    [Test]
    [Description("The place of the evacuation shuttle is free from the round start, and the rocks around it stay.")]
    public async Task EvacBerthIsClearedAtRoundStart()
    {
        await Server.WaitPost(CreateStation);
        await WaitForRocks();

        await Server.WaitAssertion(() =>
        {
            AddEvacShuttle();
            Assert.That(IsFree(Berth.BottomLeft), Is.False, "There must be a rock to clear.");

            StartRound();

            using (Assert.EnterMultipleScope())
            {
                for (var x = Berth.Left; x < Berth.Right; x++)
                {
                    for (var y = Berth.Bottom; y < Berth.Top; y++)
                    {
                        Assert.That(
                            IsFree(new Vector2i(x, y)),
                            Is.True,
                            $"The shuttle would crush a rock at {x}, {y}.");
                    }
                }

                Assert.That(IsFree(Berth.BottomLeft - new Vector2i(0, 3)), Is.False, "Only the berth must be cleared.");
            }
        });
    }

    [Test]
    [RunOnSide(Side.Server)]
    [Description("A grid that appeared after the planet, like an escape pod, stands still on bare ground too.")]
    public void LateGridIsFrozenAtRoundStart()
    {
        CreateStation();

        var pod = CreateHull(SComp<MapComponent>(_planet).MapId, new Vector2(60, 60), size: 3);
        Assert.That(
            SComp<PhysicsComponent>(pod).BodyType,
            Is.EqualTo(BodyType.Dynamic),
            "There must be something to freeze.");

        StartRound();
        AssertSettled(pod);
    }

    [Test]
    [RunOnSide(Side.Server)]
    [Description("A piece that breaks off the hull does not slide away over the ground.")]
    public void PieceOfHullStaysInPlace()
    {
        CreateStation();

        var cut = new List<(Vector2i GridIndices, Tile Tile)>();
        for (var x = 0; x < Hull.Width; x++)
        {
            cut.Add((new Vector2i(x, 2), Tile.Empty));
        }

        _map.SetTiles(_hull, cut);

        var pieces = new List<Entity<MapGridComponent>>();
        foreach (var grid in _map.GetAllGrids(SComp<MapComponent>(_planet).MapId))
        {
            if (grid.Owner != _planet.Owner)
                pieces.Add(grid);
        }

        Assert.That(pieces, Has.Count.EqualTo(2));
        pieces.ForEach(AssertSettled);
    }

    [Test]
    [Description("The station beacon brings a shuttle from another map to a dock instead of landing it on the beacon.")]
    public async Task DockBeaconBringsShuttleToDock()
    {
        await Server.WaitPost(CreateStation);

        var shuttleDock = await SendToDockBeacon();
        Assert.That(SComp<DockingComponent>(_dock).DockedWith, Is.EqualTo(shuttleDock));
    }

    [Test]
    [Description("The beacon still leads to the docks when the floor under it is gone and it lies on the ground.")]
    public async Task DockBeaconWorksWithoutFloorUnderIt()
    {
        var otherDock = EntityUid.Invalid;
        await Server.WaitPost(() =>
        {
            CreateStation();
            otherDock = SpawnNorthDock();
            _map.SetTile(_hull, _hull.Comp, SouthDockCell, Tile.Empty);
        });

        var shuttleDock = await SendToDockBeacon();
        Assert.That(SComp<DockingComponent>(otherDock).DockedWith, Is.EqualTo(shuttleDock));
    }

    [TestCase(true)]
    [TestCase(false)]
    [Description("The beacon never leads into the place of the evacuation shuttle, which would delete anyone there.")]
    public async Task DockBeaconKeepsEvacBerthFree(bool evacInNorth)
    {
        var freeDock = EntityUid.Invalid;
        await Server.WaitPost(() =>
        {
            CreateStation();
            var northDock = SpawnNorthDock();
            var evacDock = evacInNorth ? northDock : _dock;
            freeDock = evacInNorth ? _dock : northDock;

            SEntMan.EnsureComponent<PriorityDockComponent>(evacDock).Tag = EvacDockTag;
            AddEvacShuttle();
            StartRound();
        });

        var shuttleDock = await SendToDockBeacon();
        Assert.That(SComp<DockingComponent>(freeDock).DockedWith, Is.EqualTo(shuttleDock));
    }

    [Test]
    [TestOf(typeof(ShuttleSystem))]
    [RunOnSide(Side.Server)]
    [Description("A shuttle that is sent to open ground lands there and not at the origin of the map.")]
    public void ShuttleLandsWhereItWasSent()
    {
        CreateStation();

        var target = new Vector2(150, 150);
        var (shuttle, _) = CreateShuttle();

        Assert.That(_shuttle.TryFTLProximity(shuttle.Owner, new EntityCoordinates(_planet, target)), Is.True);
        Assert.That((_transform.GetWorldPosition(shuttle.Owner) - target).Length(), Is.LessThan(5f));
    }

    /// <summary>
    /// Ставит на планету станцию с одним доком, который смотрит на юг.
    /// </summary>
    private void CreateStation()
    {
        _hull = CreateHull(CreateLobbyMap(), Hull.BottomLeft);
        _dock = SpawnDock(_hull, SouthDockCell);
        _planet = CreatePlanet(Station, _hull);
        _map.InitializeMap(_planet.Owner);
    }

    private async Task WaitForRocks()
    {
        await PoolManager.WaitUntil(Server,
            () => _biome.IsAreaLoaded((_planet.Owner, SComp<BiomeComponent>(_planet)), Hull.Enlarged(PreloadRange)),
            maxTicks: 60);
    }

    /// <summary>
    /// Создаёт на отдельной карте шаттл с доком, который тоже смотрит на юг. При стыковке со станцией он развернётся.
    /// </summary>
    private (Entity<MapGridComponent> Grid, EntityUid Dock) CreateShuttle()
    {
        var mapId = CreateLobbyMap();
        _map.InitializeMap(mapId);

        var shuttle = CreateHull(mapId, Vector2.Zero, size: 3);
        return (shuttle, SpawnDock(shuttle, new Vector2i(1, 0)));
    }

    private EntityUid SpawnDock(Entity<MapGridComponent> grid, Vector2i cell)
    {
        return SEntMan.SpawnAtPosition(Airlock, _map.GridTileToLocal(grid, grid.Comp, cell));
    }

    /// <summary>
    /// Создаёт человека с разумом. Без разума шаттл не отличил бы его от животного.
    /// </summary>
    private EntityUid SpawnPlayer(EntityCoordinates spot)
    {
        var player = SSpawnAtPosition(Human, spot);
        _mind.TransferTo(_mind.CreateMind(null), player);
        return player;
    }

    private EntityUid? GetParent(EntityUid uid)
    {
        return SEntMan.GetComponentOrNull<TransformComponent>(uid)?.ParentUid;
    }

    /// <summary>
    /// Ставит станции второй док на противоположной стороне корпуса.
    /// </summary>
    private EntityUid SpawnNorthDock()
    {
        var dock = SpawnDock(_hull, NorthDockCell);
        _transform.SetLocalRotation(dock, Math.PI);
        return dock;
    }

    /// <summary>
    /// Даёт станции эвакуационный шаттл, который ждёт на отдельной карте.
    /// </summary>
    private void AddEvacShuttle()
    {
        var evac = SEntMan.EnsureComponent<StationEmergencyShuttleComponent>(_planet.Comp.Station!.Value);
#pragma warning disable RA0002 // Обычным путём шаттл появился бы только вместе с Центкомом
        evac.EmergencyShuttle = CreateShuttle().Grid.Owner;
#pragma warning restore RA0002
    }

    /// <summary>
    /// Отправляет новый шаттл с другой карты к маяку доков, дожидается прибытия и возвращает док шаттла.
    /// </summary>
    private async Task<EntityUid> SendToDockBeacon()
    {
        await OverrideCVar(Side.Server, CCVars.FTLStartupTime, 1f);
        await OverrideCVar(Side.Server, CCVars.FTLTravelTime, 3f);

        var shuttleDock = EntityUid.Invalid;
        await Server.WaitAssertion(() =>
        {
            var (shuttle, dock) = CreateShuttle();
            shuttleDock = dock;

            var console = SEntMan.SpawnAtPosition(
                ShuttleConsole,
                _map.GridTileToLocal(shuttle, shuttle.Comp, new Vector2i(1, 2)));
            var (beacon, _) = SEntMan.AllComponentsList<FtlDockBeaconComponent>().Single();

            SEntMan.EventBus.RaiseLocalEvent(console, new ShuttleConsoleFTLBeaconMessage
            {
                Beacon = SEntMan.GetNetEntity(beacon),
                UiKey = ShuttleConsoleUiKey.Key,
            });
        });

        await RunSeconds(8);
        return shuttleDock;
    }

    private void StartRound()
    {
        SEntMan.EventBus.RaiseEvent(EventSource.Local, new RoundStartedEvent(0));
    }

    /// <summary>
    /// Проверяет, что сетка стоит на планете неподвижно, а под каждой её клеткой голая земля.
    /// </summary>
    private void AssertSettled(Entity<MapGridComponent> grid)
    {
        var ground = SEntity<MapGridComponent>(_planet);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(SComp<TransformComponent>(grid).MapUid, Is.EqualTo(_planet.Owner));
            Assert.That(SComp<PhysicsComponent>(grid).BodyType, Is.EqualTo(BodyType.Static));

            foreach (var tile in _map.GetAllTiles(grid, grid.Comp))
            {
                var cell = _map.WorldToTile(
                    ground,
                    ground.Comp,
                    _map.GridTileToWorldPos(grid, grid.Comp, tile.GridIndices));

                Assert.That(_map.GetTileRef(ground, cell).Tile.IsEmpty, Is.False, $"There is no ground at {cell}.");
                Assert.That(IsFree(cell), Is.True, $"A rock stands in the hull at {cell}.");
            }
        }
    }

    private bool IsFree(Vector2i cell)
    {
        return _biome.IsBiomeTileFree(
            (_planet.Owner, SComp<BiomeComponent>(_planet), SComp<MapGridComponent>(_planet)),
            cell);
    }
}
