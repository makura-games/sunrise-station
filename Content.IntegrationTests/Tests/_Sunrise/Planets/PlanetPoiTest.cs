#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.IntegrationTests.Tests.Helpers;
using Content.Server._Sunrise.Parallax;
using Content.Server._Sunrise.Planets;
using Content.Server._Sunrise.Planets.Components;
using Content.Server._Sunrise.TileLayouts;
using Content.Server.GameTicking;
using Content.Server.GameTicking.Presets;
using Content.Server.Parallax;
using Content.Shared.CCVar;
using Content.Shared.Parallax.Biomes;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Sunrise.Planets;

/// <summary>
/// Точки интереса: где для них выбирается место, что ему мешает и что появляется на площадке.
/// </summary>
[TestOf(typeof(PlanetPoiSystem))]
public sealed class PlanetPoiTest : PlanetFixture
{
    private sealed class PlanetGeneratedListenerSystem : TestListenerSystem<PlanetGeneratedEvent>;

    private const string Station = "SunrisePlanetPoiTestStation";
    private const string OtherSeedStation = "SunrisePlanetPoiTestOtherSeedStation";
    private const string EmptyStation = "SunrisePlanetPoiTestEmptyStation";
    private const string CrowdedStation = "SunrisePlanetPoiTestCrowdedStation";
    private const string LavalandStation = "SunrisePlanetPoiTestLavalandStation";
    private const string LavalandMap = "SunrisePlanetPoiTestLavalandMap";

    private const string Rock = "WallRock";

    private const string Big = "SunrisePlanetPoiTestBig";
    private const string Small = "SunrisePlanetPoiTestSmall";
    private const string OpenGround = "SunrisePlanetPoiTestOpenGround";
    private const string Room = "SunrisePlanetPoiTestRoom";

    // Скалами заросла примерно половина земли, а сплошной камень начинается только на планете для невозможных точек.
    [TestPrototypes]
    private const string Prototypes = $@"
- type: biomeTemplate
  id: SunrisePlanetPoiTestCaves
  layers:
  - !type:BiomeTileLayer
    threshold: -1
    tile: FloorAsteroidSand
  - !type:BiomeEntityLayer
    threshold: 0
    noise:
      seed: 1
      frequency: 0.1
    allowedTiles:
    - FloorAsteroidSand
    entities:
    - {Rock}

- type: biomeTemplate
  id: SunrisePlanetPoiTestSolidRock
  layers:
  - !type:BiomeTileLayer
    threshold: -1
    tile: FloorAsteroidSand
  - !type:BiomeEntityLayer
    threshold: -1
    allowedTiles:
    - FloorAsteroidSand
    entities:
    - {Rock}

- type: planetPoi
  id: SunrisePlanetPoiTestBig
  source: !type:EntityPoiSource
    prototype: Table
  radius: 6
  spacing: 5
  minDistance: 0
  maxDistance: 40

- type: planetPoi
  id: SunrisePlanetPoiTestSmall
  source: !type:EntityPoiSource
    prototype: Table
  radius: 2
  spacing: 12
  minDistance: 40
  maxDistance: 500

- type: planetPoi
  id: SunrisePlanetPoiTestOpenGround
  source: !type:EntityPoiSource
    prototype: Table
  radius: 2
  spacing: 0
  clear: false

- type: planetPoi
  id: SunrisePlanetPoiTestBeyondTheEdge
  source: !type:EntityPoiSource
    prototype: Table
  minDistance: 150

- type: planetPoi
  id: SunrisePlanetPoiTestBuried
  source: !type:EntityPoiSource
    prototype: Table
  minDistance: 40
  maxDistance: 80

- type: planetPoi
  id: SunrisePlanetPoiTestRoom
  source: !type:RoomPoiSource
    tags:
    - SalvageExperiment
  radius: 10

- type: planetProfile
  id: SunrisePlanetPoiTest
  name: sunrise-planets-lavaland-name
  range: 100
  preloadRange: 8
  zones:
  - id: Caves
    biome: SunrisePlanetPoiTestCaves
  atmosphere:
    volume: 2500
  components:
  - type: TestListener
  pois:
  - poi: SunrisePlanetPoiTestSmall
    count: {{ min: 4, max: 4 }}
  - poi: SunrisePlanetPoiTestBig
    count: {{ min: 3, max: 3 }}

- type: planetProfile
  id: SunrisePlanetPoiTestEmpty
  name: sunrise-planets-lavaland-name
  range: 100
  preloadRange: 8
  zones:
  - id: Caves
    biome: SunrisePlanetPoiTestCaves
  atmosphere:
    volume: 2500

- type: planetProfile
  id: SunrisePlanetPoiTestCrowded
  name: sunrise-planets-lavaland-name
  range: 100
  preloadRange: 8
  zones:
  - id: Caves
    maxDistance: 30
    biome: SunrisePlanetPoiTestCaves
  - id: SolidRock
    biome: SunrisePlanetPoiTestSolidRock
  atmosphere:
    volume: 2500
  components:
  - type: TestListener
  pois:
  - poi: SunrisePlanetPoiTestBeyondTheEdge
  - poi: SunrisePlanetPoiTestBuried
  - poi: SunrisePlanetPoiTestBig

- type: entity
  id: {Station}
  parent: BaseStation
  components:
  - type: StationPlanet
    profile: SunrisePlanetPoiTest
    seed: 7

- type: entity
  id: {OtherSeedStation}
  parent: BaseStation
  components:
  - type: StationPlanet
    profile: SunrisePlanetPoiTest
    seed: 8

- type: entity
  id: {EmptyStation}
  parent: BaseStation
  components:
  - type: StationPlanet
    profile: SunrisePlanetPoiTestEmpty

- type: entity
  id: {CrowdedStation}
  parent: BaseStation
  components:
  - type: StationPlanet
    profile: SunrisePlanetPoiTestCrowded

- type: entity
  id: {LavalandStation}1
  parent: BaseStation
  components:
  - type: StationPlanet
    profile: SunriseLavaland
    seed: 1

- type: entity
  id: {LavalandStation}2
  parent: BaseStation
  components:
  - type: StationPlanet
    profile: SunriseLavaland
    seed: 2

- type: entity
  id: {LavalandStation}3
  parent: BaseStation
  components:
  - type: StationPlanet
    profile: SunriseLavaland
    seed: 3

- type: gameMap
  id: {LavalandMap}
  mapName: {LavalandMap}
  mapPath: /Maps/Test/empty.yml
  minPlayers: 0
  stations:
    Empty:
      stationProto: StandardNanotrasenStation
      components:
      - type: StationNameSetup
        mapNameTemplate: ""Empty""
      - type: StationJobs
        availableJobs:
          Passenger: [ -1, -1 ]
      - type: StationPlanet
        profile: SunriseLavaland
        seed: 1
";

    // Любое место на пустой планете, где уместится маленькая точка.
    private static readonly PlanetSpotQuery AnySpot = new(20, 90, 2, 0, false);

    // Типизированная пустота выбирает перегрузку, которая не смотрит на реальные тайлы.
    private static readonly Entity<MapGridComponent>? NoGrid = null;

    [SidedDependency(Side.Server)] private readonly BiomeSystem _biome = default!;
    [SidedDependency(Side.Server)] private readonly GameTicker _ticker = default!;
    [SidedDependency(Side.Server)] private readonly ITileDefinitionManager _tileDefs = default!;
    [SidedDependency(Side.Server)] private readonly PlanetGeneratedListenerSystem _generated = default!;
    [SidedDependency(Side.Server)] private readonly PlanetPoiSystem _poi = default!;
    [SidedDependency(Side.Server)] private readonly PlanetSystem _planet = default!;
    [SidedDependency(Side.Server)] private readonly SharedMapSystem _map = default!;
    [SidedDependency(Side.Server)] private readonly TileLayoutSystem _layout = default!;

    private static PoolSettings PsLobby => new() { InLobby = true };

    // Карта с заготовками комнат остаётся на сервере после теста.
    private static PoolSettings PsDirty => new() { Dirty = true };

    [Test]
    [RunOnSide(Side.Server)]
    public void SeedDecidesThePlan()
    {
        var plan = GetPlan(CreatePlanet(Station));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(plan, Has.Count.EqualTo(7));
            Assert.That(GetPlan(CreatePlanet(Station)), Is.EqualTo(plan));
            Assert.That(GetPlan(CreatePlanet(OtherSeedStation)), Is.Not.EqualTo(plan));
        }
    }

    [TestCase(Station)]
    [TestCase(OtherSeedStation)]
    [RunOnSide(Side.Server)]
    public void PlanKeepsDistances(string station)
    {
        var planet = CreatePlanet(station);
        var range = SProtoMan.Index(planet.Comp.Profile).Range;
        var pois = planet.Comp.Pois;

        using (Assert.EnterMultipleScope())
        {
            for (var i = 0; i < pois.Count; i++)
            {
                var poi = SProtoMan.Index(pois[i].Prototype);
                var distance = _planet.GetStationDistance(planet, pois[i].Tile + Vector2Helpers.Half);

                // Площадка не заходит ни под корпус, ни за край карты
                Assert.That(distance, Is.InRange(
                    MathF.Max(poi.MinDistance, poi.Radius),
                    MathF.Min(poi.MaxDistance, range - poi.Radius)), poi.ID);

                for (var j = 0; j < i; j++)
                {
                    var other = SProtoMan.Index(pois[j].Prototype);
                    var gap = (pois[i].Tile - pois[j].Tile).Length - poi.Radius - other.Radius;
                    Assert.That(
                        gap,
                        Is.GreaterThanOrEqualTo(MathF.Max(poi.Spacing, other.Spacing)),
                        $"{poi.ID} and {other.ID}");
                }
            }
        }
    }

    [Test]
    public async Task ImpossiblePoisAreSkipped()
    {
        Entity<PlanetComponent> planet = default;

        await Server.WaitAssertion(() =>
        {
            planet = CreatePlanet(CrowdedStation);
            Assert.That(
                planet.Comp.Pois.Select(poi => poi.Prototype),
                Is.EqualTo(new ProtoId<PlanetPoiPrototype>[] { Big }));
            Assert.That(_generated.Count(planet), Is.Zero, "Nothing stands on the planet yet");
        });

        await Server.WaitRunTicks(10);

        await Server.WaitAssertion(() =>
        {
            using (Assert.EnterMultipleScope())
            {
                Assert.That(_map.IsPaused(planet.Owner), Is.True, "The planet is prepared before the round");
                Assert.That(planet.Comp!.Pois.Single().Entities, Has.Count.EqualTo(1));
                Assert.That(_generated.Count(planet), Is.EqualTo(1));
                Assert.That(SEntMan.HasComponent<ActivePlanetGenerationComponent>(planet), Is.False);
            }
        });
    }

    [Test]
    public async Task PoiStandsOnClearedGround()
    {
        Entity<PlanetComponent> planet = default;

        await Server.WaitPost(() => planet = CreatePlanet(Station));
        await PoolManager.WaitUntil(Server, () => _generated.Count(planet) > 0, maxTicks: 30);

        // Когда загрузится местность вокруг, скалы должны встать только за краем площадки
        foreach (var poi in planet.Comp!.Pois)
        {
            await LoadSite(planet, poi.Tile, SProtoMan.Index(poi.Prototype).Radius);
        }

        await Server.WaitAssertion(() =>
        {
            var ground = SEntity<MapGridComponent>(planet);
            var cleared = 0;

            using (Assert.EnterMultipleScope())
            {
                foreach (var poi in planet.Comp.Pois)
                {
                    var table = poi.Entities.Single();
                    Assert.That(
                        SComp<TransformComponent>(table).LocalPosition,
                        Is.EqualTo(poi.Tile + Vector2Helpers.Half));

                    foreach (var tile in GetSite(poi.Tile, SProtoMan.Index(poi.Prototype).Radius))
                    {
                        if (IsNaturallyBlocked(planet, tile))
                            cleared++;

                        Assert.That(
                            _map.GetTileRef(ground, tile).Tile.IsEmpty,
                            Is.False,
                            $"There is no ground at {tile}");
                        Assert.That(_map.GetAnchoredEntities(ground, tile).ToList(),
                            Is.EqualTo(tile == poi.Tile ? poi.Entities : []), $"{poi.Prototype} at {tile}");
                    }
                }
            }

            Assert.That(cleared, Is.Positive, "There was nothing to clear");
        });
    }

    [Test]
    [RunOnSide(Side.Server)]
    public void PoiWithoutClearingNeedsOpenGround()
    {
        var planet = CreatePlanet(EmptyStation);

        for (var i = 0; i < 5; i++)
        {
            Assert.That(_poi.TrySpawnPoi(planet, OpenGround, out var poi), Is.True);
            Assert.That(GetSite(poi.Tile, SProtoMan.Index<PlanetPoiPrototype>(OpenGround).Radius),
                Has.None.Matches<Vector2i>(tile => IsNaturallyBlocked(planet, tile)));
        }
    }

    [Test]
    [RunOnSide(Side.Server)]
    public void FoundSpotFitsThePoi()
    {
        var planet = CreatePlanet(EmptyStation);
        var query = PlanetPoiSystem.GetQuery(SProtoMan.Index<PlanetPoiPrototype>(OpenGround), avoidPlayers: false);

        for (var i = 0; i < 5; i++)
        {
            Assert.That(_poi.TryFindSpot(planet, query, out var tile), Is.True);
            Assert.That(_poi.TrySpawnPoi(planet, OpenGround, tile, out _), Is.True, $"{tile} does not suit the point");
        }
    }

    [Test]
    [RunOnSide(Side.Server)]
    public void SpotIsNearTheGivenTile()
    {
        var planet = CreatePlanet(EmptyStation);
        var near = new Vector2i(60, 40);
        var query = AnySpot with { Near = near, NearRadius = 10 };

        for (var i = 0; i < 20; i++)
        {
            Assert.That(_poi.TryFindSpot(planet, query, out var tile), Is.True);
            Assert.That((tile - near).Length, Is.LessThanOrEqualTo(10f), $"{tile} is too far");
            Assert.That(IsNaturallyBlocked(planet, tile), Is.False, $"There is no way to {tile}");
        }

        // Рядом с корпусом подходящих мест нет: расстояние до станции важнее
        Assert.That(_poi.TryFindSpot(planet, query with { Near = Hull.BottomLeft }, out _), Is.False);
    }

    [TestCase("MobHuman", false)]
    [TestCase("MobObserver", true, Description = "При призраке можно")]
    public async Task SpotIsOutOfSightOfPlayers(string mob, bool found)
    {
        var session = await Server.AddDummySession();

        await Server.WaitAssertion(() =>
        {
            var planet = CreatePlanet(EmptyStation);

            // Пока карта на паузе, играть на ней некому
            _map.InitializeMap(planet.Owner);

            var near = new Vector2i(60, 40);
            var player = SSpawnAtPosition(mob, new EntityCoordinates(planet, near + Vector2Helpers.Half));
            Assert.That(Server.PlayerMan.SetAttachedEntity(session, player), Is.True);

            var query = AnySpot with { AvoidPlayers = true, Near = near, NearRadius = 10 };
            using (Assert.EnterMultipleScope())
            {
                Assert.That(_poi.TryFindSpot(planet, query, out _), Is.EqualTo(found));
                Assert.That(_poi.TryFindSpot(planet, query with { AvoidPlayers = false }, out _), Is.True);
                Assert.That(_poi.TryFindSpot(planet, query with { Near = new Vector2i(-40, -30) }, out _), Is.True);
            }
        });
    }

    [TestCase("WallSolid", 2, false, Description = "На краю площадки")]
    [TestCase("WallSolid", 3, true, Description = "За краем площадки")]
    [TestCase("CableApcExtension", 1, false, Description = "Ходить не мешает, но проложен игроками")]
    [TestCase("MobMouse", 1, false, Description = "Живое существо")]
    public async Task ObstacleOnTheSite(string obstacle, int offset, bool fits)
    {
        Entity<PlanetComponent> planet = default;
        EntityUid uid = default;
        Vector2i tile = default;

        await Server.WaitAssertion(() =>
        {
            planet = CreatePlanet(EmptyStation);
            tile = FindSpot(planet);

            // На незагруженной земле тайла ещё нет, а без него постройка не закрепится
            var ground = SEntity<MapGridComponent>(planet);
            var index = tile + new Vector2i(offset, 0);
            _map.SetTile(ground, index, new Tile(_tileDefs["Plating"].TileId));
            uid = SSpawnAtPosition(obstacle, _map.GridTileToLocal(ground.Owner, ground.Comp, index));
        });
        await Server.WaitRunTicks(1);

        await Server.WaitAssertion(() =>
        {
            Assert.That(_poi.TrySpawnPoi(planet, Small, tile, out _), Is.EqualTo(fits));
            if (fits)
                return;

            SDeleteNow(uid);
            Assert.That(_poi.TrySpawnPoi(planet, Small, tile, out _), Is.True, "The obstacle is gone");
        });
    }

    [TestCase(2, false)]
    [TestCase(4, true)]
    [RunOnSide(Side.Server)]
    public void GridOnTheSite(int offset, bool fits)
    {
        var planet = CreatePlanet(EmptyStation);
        var tile = FindSpot(planet);
        CreateHull(SComp<MapComponent>(planet).MapId, tile + new Vector2i(offset, 0), size: 1);

        Assert.That(_poi.TrySpawnPoi(planet, Small, tile, out _), Is.EqualTo(fits));
    }

    [Test]
    [RunOnSide(Side.Server)]
    public void PoisDoNotShareTiles()
    {
        var planet = CreatePlanet(EmptyStation);
        var tile = FindSpot(planet);
        var touching = tile + new Vector2i(5, 0);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(_poi.TrySpawnPoi(planet, Small, tile, out _), Is.True);
            Assert.That(_poi.TrySpawnPoi(planet, Small, tile + new Vector2i(4, 0), out _), Is.False);
            Assert.That(_poi.TrySpawnPoi(planet, Small, touching, out _), Is.True);
            Assert.That(planet.Comp.Pois.Select(poi => poi.Tile), Is.EqualTo(new[] { tile, touching }));
        }
    }

    [Test]
    public async Task NaturalRocksGiveWay()
    {
        var radius = SProtoMan.Index<PlanetPoiPrototype>(Big).Radius;
        Entity<PlanetComponent> planet = default;
        Vector2i tile = default;

        await Server.WaitAssertion(() =>
        {
            planet = CreatePlanet(EmptyStation);

            // Площадка без единой скалы ничего не докажет
            do
            {
                tile = FindSpot(planet, radius);
            } while (!GetSite(tile, radius).Any(index => IsNaturallyBlocked(planet, index)));
        });
        await LoadSite(planet, tile, radius);

        await Server.WaitAssertion(() =>
        {
            var ground = SEntity<MapGridComponent>(planet);
            var rocky = GetSite(tile, radius)
                .Where(index => _map.GetAnchoredEntities(ground, index).Any())
                .ToList();
            Assert.That(rocky, Is.Not.Empty);

            // За такой скалой биом не следит, как и за той, которую повредили, прежде чем чанк выгрузился
            SDeleteNow(_map.GetAnchoredEntities(ground, rocky[0]).Single());
            SSpawnAtPosition(Rock, _map.GridTileToLocal(ground.Owner, ground.Comp, rocky[0]));

            Assert.That(_poi.TrySpawnPoi(planet, Big, tile, out _), Is.True);
        });
        await Server.WaitRunTicks(1);

        await Server.WaitAssertion(() =>
        {
            var ground = SEntity<MapGridComponent>(planet);
            var left = GetSite(tile, radius).Where(index => _map.GetAnchoredEntities(ground, index).Any());
            Assert.That(left, Is.EqualTo(new[] { tile }), "Only the point itself must be left");
        });
    }

    [Test]
    [PairConfig(nameof(PsDirty))]
    [RunOnSide(Side.Server)]
    public void RoomFitsItsSite()
    {
        var planet = CreatePlanet(EmptyStation);
        Assert.That(_poi.TrySpawnPoi(planet, Room, out var poi), Is.True);
        Assert.That(poi.Entities, Is.Not.Empty);

        var radius = SProtoMan.Index<PlanetPoiPrototype>(Room).Radius;
        using (Assert.EnterMultipleScope())
        {
            foreach (var uid in poi.Entities)
            {
                var xform = SComp<TransformComponent>(uid);
                var distance = Vector2.Distance(xform.LocalPosition, poi.Tile + Vector2Helpers.Half);

                Assert.That(xform.ParentUid, Is.EqualTo(planet.Owner), SToPrettyString(uid));
                Assert.That(distance, Is.LessThanOrEqualTo(radius + 1f), SToPrettyString(uid));
            }
        }
    }

    [Test]
    [RunOnSide(Side.Server)]
    public void EveryPoiFitsItsSite()
    {
        using (Assert.EnterMultipleScope())
        {
            foreach (var poi in SProtoMan.EnumeratePrototypes<PlanetPoiPrototype>())
            {
                if (Pair.IsTestPrototype(poi))
                    continue;

                Assert.That(MathF.Max(poi.MinDistance, poi.Radius), Is.LessThanOrEqualTo(poi.MaxDistance), poi.ID);

                if (poi.Source is not LayoutPoiSource source)
                    continue;

                var corner = _layout.GetSize(SProtoMan.Index(source.Layout)) / 2;
                Assert.That(corner.Length, Is.LessThanOrEqualTo((float) poi.Radius), $"{source.Layout} at {poi.ID}");
            }
        }
    }

    [TestCase(1)]
    [TestCase(2)]
    [TestCase(3)]
    [RunOnSide(Side.Server)]
    public void LavalandHasPlaceForEveryPoi(int seed)
    {
        var planet = CreatePlanet(LavalandStation + seed);

        using (Assert.EnterMultipleScope())
        {
            foreach (var entry in SProtoMan.Index(planet.Comp.Profile).Pois)
            {
                var count = planet.Comp.Pois.Count(poi => poi.Prototype == entry.Poi);
                Assert.That(count, Is.InRange((int) entry.Count.Min, (int) entry.Count.Max), entry.Poi.Id);
            }
        }
    }

    [Test]
    [PairConfig(nameof(PsLobby))]
    public async Task RoundStartsOnReadyPlanet()
    {
        await OverrideCVar(Side.Server, CCVars.GameMap, LavalandMap);

        await Server.WaitAssertion(() =>
        {
            // Случайному режиму могло бы не хватить игроков, и раунд бы не начался
            _ticker.SetGamePreset((GamePresetPrototype?) null);
            _ticker.ToggleReadyAll(true);
            _ticker.StartRound();

            // Ни одного тика ещё не прошло, а игроки уже на планете
            Assert.That(_ticker.RunLevel, Is.EqualTo(GameRunLevel.InRound));
            var planet = SEntMan.AllEntities<PlanetComponent>().Single();

            using (Assert.EnterMultipleScope())
            {
                Assert.That((_map.IsInitialized(planet.Owner), _map.IsPaused(planet.Owner)), Is.EqualTo((true, false)));
                Assert.That(SEntMan.HasComponent<ActivePlanetGenerationComponent>(planet), Is.False);
                Assert.That(planet.Comp.Pois, Is.Not.Empty);

                foreach (var poi in planet.Comp.Pois)
                {
                    Assert.That(poi.Entities.Select(uid => SComp<MetaDataComponent>(uid).EntityLifeStage),
                        Is.Not.Empty.And.All.EqualTo(EntityLifeStage.MapInitialized), poi.Prototype.Id);
                }
            }
        });

        // Клиент получает ту же землю и обязан понять её слои
        await RunTicksSync(10);

        await Server.WaitAssertion(() =>
        {
            // Капсула обходит точку, только пока от неё что-то осталось, а спавнер исчез бы в первый же тик
            using (Assert.EnterMultipleScope())
            {
                foreach (var poi in SEntMan.AllEntities<PlanetComponent>().Single().Comp.Pois)
                {
                    Assert.That(
                        poi.Entities,
                        Has.Some.Matches<EntityUid>(uid => !SEntMan.Deleted(uid)),
                        $"Nothing is left of {poi.Prototype}");
                }
            }

            _ticker.RestartRound();
            Assert.That(SEntMan.AllEntities<PlanetComponent>(), Is.Empty);
        });
    }

    private static List<(string Poi, Vector2i Tile)> GetPlan(Entity<PlanetComponent> planet)
    {
        return planet.Comp.Pois.Select(poi => (poi.Prototype.Id, poi.Tile)).ToList();
    }

    private Vector2i FindSpot(Entity<PlanetComponent> planet, int radius = 2)
    {
        Assert.That(_poi.TryFindSpot(planet, AnySpot with { Radius = radius }, out var tile), Is.True);
        return tile;
    }

    /// <summary>
    /// Загружает местность под площадкой, как это сделал бы подошедший игрок.
    /// </summary>
    private async Task LoadSite(Entity<PlanetComponent> planet, Vector2i centre, int radius)
    {
        var area = new Box2i(centre - radius, centre + radius + 1);

        await Server.WaitPost(() => _biome.PinArea(SEntity<BiomeStreamingComponent>(planet), area));
        await PoolManager.WaitUntil(
            Server,
            () => _biome.IsAreaLoaded(SEntity<BiomeComponent>(planet), area),
            maxTicks: 60);
    }

    /// <summary>
    /// Ставит ли сюда что-нибудь сам биом, что бы здесь ни стояло сейчас.
    /// </summary>
    private bool IsNaturallyBlocked(Entity<PlanetComponent> planet, Vector2i tile)
    {
        return _biome.TryGetEntity(tile, SComp<BiomeComponent>(planet), NoGrid, out _);
    }

    private static IEnumerable<Vector2i> GetSite(Vector2i centre, int radius)
    {
        for (var x = -radius; x <= radius; x++)
        {
            for (var y = -radius; y <= radius; y++)
            {
                var offset = new Vector2i(x, y);
                if (offset.Length <= radius)
                    yield return centre + offset;
            }
        }
    }
}
