#nullable enable
using System.Numerics;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.IntegrationTests.Tests.Helpers;
using Content.Server._Sunrise.Parallax;
using Content.Server._Sunrise.Planets;
using Content.Server._Sunrise.Planets.Components;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Parallax;
using Content.Server.Shuttles.Components;
using Content.Server.Shuttles.Systems;
using Content.Server.Station.Systems;
using Content.Shared.Atmos;
using Content.Shared.Atmos.Components;
using Content.Shared.Light.Components;
using Content.Shared.Parallax.Biomes;
using Content.Shared.Salvage;
using Content.Shared.Shuttles.Components;
using Content.Shared.Station.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Physics;

namespace Content.IntegrationTests.Tests._Sunrise.Planets;

/// <summary>
/// Превращение карты станции в планету: положение сеток, земля, воздух, свет, граница и связь планеты со станцией.
/// </summary>
[TestOf(typeof(PlanetSystem))]
public sealed class PlanetSetupTest : PlanetFixture
{
    private const string Lavaland = "SunriseLavaland";
    private const string Station = "SunrisePlanetSetupTestStation";
    private const string OtherStation = "SunrisePlanetSetupTestOtherStation";

    private const int Seed = 7;
    private const int OtherSeed = 8;
    private const int PreloadRange = 8;

    /// <summary>
    /// Где в осях корпуса стоит начало координат пристыкованного к нему шаттла.
    /// </summary>
    private static readonly Vector2 ShuttleOffset = new(1, -3);

    // Скалы стоят на каждой клетке первой зоны, поэтому пустое место под корпусом случайностью быть не может.
    [TestPrototypes]
    private static readonly string Prototypes = $@"
- type: biomeTemplate
  id: SunrisePlanetSetupTestRocks
  layers:
  - !type:BiomeTileLayer
    threshold: -1
    tile: FloorAsteroidSand
  - !type:BiomeEntityLayer
    threshold: -1
    allowedTiles:
    - FloorAsteroidSand
    entities:
    - WallRock

- type: biomeTemplate
  id: SunrisePlanetSetupTestPlain
  layers:
  - !type:BiomeTileLayer
    threshold: -1
    tile: FloorBasalt

- type: planetProfile
  id: SunrisePlanetSetupTest
  name: sunrise-planets-lavaland-name
  range: 100
  preloadRange: {PreloadRange}
  zones:
  - id: Rocks
    maxDistance: 10
    biome: SunrisePlanetSetupTestRocks
  - id: Plain
    biome: SunrisePlanetSetupTestPlain
  atmosphere:
    volume: 2500
    temperature: 250
    moles:
      Oxygen: 10
      CarbonDioxide: 5
  mapLight: ""#102030""
  beaconsOnly: true
  components:
  - type: TestListener
  - type: BiomeStreaming
    unloadDelay: 90

- type: entity
  id: {Station}
  parent: BaseStation
  components:
  - type: StationPlanet
    profile: SunrisePlanetSetupTest
    seed: {Seed}

- type: entity
  id: {OtherStation}
  parent: BaseStation
  components:
  - type: StationPlanet
    profile: SunrisePlanetSetupTest
    seed: {OtherSeed}
";

    [SidedDependency(Side.Server)] private readonly AtmosphereSystem _atmosphere = default!;
    [SidedDependency(Side.Server)] private readonly BiomeSystem _biome = default!;
    [SidedDependency(Side.Server)] private readonly DockingSystem _docking = default!;
    [SidedDependency(Side.Server)] private readonly ITileDefinitionManager _tileDefs = default!;
    [SidedDependency(Side.Server)] private readonly PlanetSystem _planet = default!;
    [SidedDependency(Side.Server)] private readonly SharedMapSystem _map = default!;
    [SidedDependency(Side.Server)] private readonly SharedTransformSystem _transform = default!;
    [SidedDependency(Side.Server)] private readonly StationSystem _station = default!;

    [TestCase(20.3f, -7.6f, 100f)]
    [TestCase(-512.7f, 833.2f, 211f)]
    [TestCase(0.3f, -0.4f, 0f, Description = "После округления корпус встал бы ровно в начало карты")]
    [TestCase(-1f, 3f, 0f, Description = "В начале карты стоит шаттл")]
    [RunOnSide(Side.Server)]
    public void GridsStandOnWholeTiles(float x, float y, float degrees)
    {
        var (hull, shuttle, hullDock, shuttleDock) =
            CreateDockedPair(CreateLobbyMap(), new Vector2(x, y), Angle.FromDegrees(degrees));

        var planet = CreatePlanet(Station, hull, shuttle);

        var hullXform = SComp<TransformComponent>(hull);
        var shuttleXform = SComp<TransformComponent>(shuttle);
        var offset = (-hullXform.LocalRotation).RotateVec(shuttleXform.LocalPosition - hullXform.LocalPosition);

        using (Assert.EnterMultipleScope())
        {
            AssertOnWholeTiles("Hull", hullXform);
            AssertOnWholeTiles("Shuttle", shuttleXform);

            Assert.That(
                (offset - ShuttleOffset).Length(),
                Is.LessThan(0.01f),
                $"The shuttle is at {offset} from the hull");
            Assert.That(shuttleXform.LocalRotation.EqualsApprox(hullXform.LocalRotation, 0.001), Is.True);
            AssertDocked(hullDock, shuttleDock);

            var centre = _transform.ToWorldPosition(new EntityCoordinates(hull, 2.5f, 2.5f));
            Assert.That(planet.Comp.Bounds.Size, Is.EqualTo(new Vector2i(5, 5)));
            Assert.That((planet.Comp.Bounds.Center - centre).Length(), Is.LessThan(0.01f));
        }
    }

    [Test]
    public async Task FarGridsLiveOnTheirOwnMap()
    {
        EntityUid detached = default;

        await Server.WaitAssertion(() =>
        {
            var mapId = CreateLobbyMap();
            // Главный корпус станции - самый большой
            var main = CreateHull(mapId, Hull.BottomLeft, size: 7);
            var (hull, shuttle, hullDock, shuttleDock) = CreateDockedPair(mapId, new Vector2(9998, 4), Angle.Zero);

            var planet = CreatePlanet(Station, main, hull, shuttle);
            var station = planet.Comp.Station;

            Assert.That(planet.Comp.DetachedMap, Is.Not.Null);
            detached = planet.Comp.DetachedMap!.Value;

            using (Assert.EnterMultipleScope())
            {
                Assert.That(SComp<TransformComponent>(main).MapUid, Is.EqualTo(planet.Owner));
                Assert.That(SComp<TransformComponent>(hull).MapUid, Is.EqualTo(detached));
                Assert.That(SComp<TransformComponent>(shuttle).MapUid, Is.EqualTo(detached));
                AssertDocked(hullDock, shuttleDock);

                Assert.That(SComp<StationDataComponent>(station!.Value).Grids,
                    Is.EquivalentTo(new[] { main.Owner, hull.Owner, shuttle.Owner }));
                Assert.That(SComp<StationMemberComponent>(hull).Station, Is.EqualTo(station));
                Assert.That(SComp<StationMemberComponent>(shuttle).Station, Is.EqualTo(station));
            }

            // О второй карте не знает никто, кроме планеты, поэтому она во всём следует за главной
            AssertMapState(detached, initialized: false, paused: true);
            _map.InitializeMap(planet.Owner);
            AssertMapState(detached, initialized: true, paused: false);
            _map.SetPaused(planet.Owner, true);
            AssertMapState(detached, initialized: true, paused: true);
            _map.SetPaused(planet.Owner, false);
            AssertMapState(detached, initialized: true, paused: false);

            SDeleteNow(planet);
        });

        await Server.WaitRunTicks(1);
        await Server.WaitAssertion(() =>
            Assert.That(SEntMan.Deleted(detached), Is.True, "The second map outlived the planet"));
    }

    [Test]
    [RunOnSide(Side.Server)]
    public void SkyFollowsTheProfile()
    {
        var planet = CreatePlanet(Station);

        // Погода и всё остальное из профиля должны попасть на карту до её инициализации
        Assert.That(SEntMan.HasComponent<TestListenerComponent>(planet), Is.True);
        Assert.That(SComp<BiomeStreamingComponent>(planet).UnloadDelay, Is.EqualTo(TimeSpan.FromSeconds(90)));
        _map.InitializeMap(planet.Owner);

        var profile = SProtoMan.Index(planet.Comp.Profile);
        var observer = SSpawnAtPosition(null, new EntityCoordinates(planet, 30.5f, 30.5f));
        var air = _atmosphere.GetContainingMixture(observer);

        Assert.That(air, Is.Not.Null);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(air!.Pressure, Is.EqualTo(profile.Atmosphere.Pressure).Within(0.01f).And.GreaterThan(1f));
            Assert.That(air.GetMoles(Gas.CarbonDioxide), Is.EqualTo(5f).Within(0.01f));
            Assert.That(air.GetMoles(Gas.Nitrogen), Is.EqualTo(0f).Within(0.01f), "Breathable air of a usual planet");
            Assert.That(SComp<MapAtmosphereComponent>(planet).Space, Is.False);

            Assert.That(SComp<MapLightComponent>(planet).AmbientLightColor, Is.EqualTo(profile.MapLight));
            Assert.That(SComp<LightCycleComponent>(planet).Enabled, Is.False);
            Assert.That(SEntMan.HasComponent<SunShadowComponent>(planet), Is.False);
            Assert.That(SEntMan.HasComponent<SunShadowCycleComponent>(planet), Is.False);
        }
    }

    [Test]
    [RunOnSide(Side.Server)]
    public void LavalandAirIsThinButDoesNotHurt()
    {
        var pressure = SProtoMan.Index<PlanetProfilePrototype>(Lavaland).Atmosphere.Pressure;
        Assert.That(pressure, Is.InRange(Atmospherics.HazardLowPressure, Atmospherics.WarningLowPressure));
    }

    [Test]
    public async Task GroundUnderTheHullIsBare()
    {
        Entity<PlanetComponent> planet = default;
        await Server.WaitPost(() => planet = CreatePlanet(Station));

        // Местность вокруг станции загружается ещё в лобби, пока карта стоит на паузе
        await PoolManager.WaitUntil(Server, () => IsPreloaded(planet), maxTicks: 60);
        await Server.WaitAssertion(() =>
        {
            AssertBareUnderHull(planet);
            _map.InitializeMap(planet.Owner);
        });

        await Server.WaitRunTicks(5);
        await Server.WaitAssertion(() => AssertBareUnderHull(planet));
    }

    [Test]
    [RunOnSide(Side.Server)]
    public void ZonesAreMeasuredFromTheHull()
    {
        var planet = CreatePlanet(Station);

        // При инициализации биом возвращает себе шаблон, если тот указан
        _map.InitializeMap(planet.Owner);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(_planet.GetStationDistance(planet, new Vector2(12, 12)), Is.EqualTo(0f));
            Assert.That(_planet.GetStationDistance(planet, new Vector2(25, 12)), Is.EqualTo(10f).Within(0.001f));
            Assert.That(_planet.GetStationDistance(planet, new Vector2(7, 6)), Is.EqualTo(5f).Within(0.001f));

            Assert.That(GetZoneAndGround(planet, new Vector2i(20, 12)), Is.EqualTo(("Rocks", "FloorAsteroidSand")));
            Assert.That(GetZoneAndGround(planet, new Vector2i(12, 2)), Is.EqualTo(("Rocks", "FloorAsteroidSand")));
            Assert.That(GetZoneAndGround(planet, new Vector2i(30, 12)), Is.EqualTo(("Plain", "FloorBasalt")));
            Assert.That(GetZoneAndGround(planet, new Vector2i(-40, -40)), Is.EqualTo(("Plain", "FloorBasalt")));
        }
    }

    [Test]
    [RunOnSide(Side.Server)]
    public void BorderAndFlightsFollowTheProfile()
    {
        var planet = CreatePlanet(Station);
        _map.InitializeMap(planet.Owner);

        var profile = SProtoMan.Index(planet.Comp.Profile);
        var border = SComp<RestrictedRangeComponent>(planet);
        var destination = SComp<FTLDestinationComponent>(planet);

        using (Assert.EnterMultipleScope())
        {
            foreach (var corner in new Vector2[] { Hull.BottomLeft, Hull.BottomRight, Hull.TopLeft, Hull.TopRight })
            {
                Assert.That(
                    border.Range - (corner - border.Origin).Length(),
                    Is.GreaterThanOrEqualTo(profile.Range - 0.01f),
                    $"The border is too close to {corner}");
            }

            // Кольцо вокруг карты появляется при её инициализации, и к этому времени поля уже должны быть заполнены
            Assert.That(SEntMan.EntityExists(border.BoundaryEntity), Is.True);
            Assert.That(_transform.GetWorldPosition(border.BoundaryEntity), Is.EqualTo(Hull.Center));

            Assert.That(destination.Enabled, Is.True);
            Assert.That(destination.RequireCoordinateDisk, Is.False);
            Assert.That(destination.BeaconsOnly, Is.True);
        }
    }

    [Test]
    public async Task PlanetOutlivesItsStation()
    {
        Entity<PlanetComponent> planet = default;
        EntityUid station = default;

        await Server.WaitPost(() =>
        {
            planet = CreatePlanet(Station);
            station = planet.Comp.Station!.Value;
            _station.DeleteStation(station);
        });
        await Server.WaitRunTicks(1);

        await Server.WaitAssertion(() =>
        {
            using (Assert.EnterMultipleScope())
            {
                Assert.That(SEntMan.Deleted(station), Is.True);
                Assert.That(planet.Comp!.Station, Is.Null);
                Assert.That(_planet.TryGetPlanet(planet, out _), Is.True);
                Assert.That(_planet.TryGetStationPlanet(station, out _), Is.False);
            }
        });
    }

    [Test]
    [RunOnSide(Side.Server)]
    public void PlanetsDoNotMix()
    {
        var first = CreatePlanet(Station);
        var second = CreatePlanet(OtherStation);
        var firstStation = first.Comp.Station!.Value;
        var secondStation = second.Comp.Station!.Value;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(second.Owner, Is.Not.EqualTo(first.Owner));
            Assert.That(SComp<BiomeComponent>(first).Seed, Is.EqualTo(Seed));
            Assert.That(SComp<BiomeComponent>(second).Seed, Is.EqualTo(OtherSeed));

            Assert.That(_planet.TryGetStationPlanet(firstStation, out var found), Is.True);
            Assert.That(found.Owner, Is.EqualTo(first.Owner));
        }

        SDeleteNow(first);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(_planet.TryGetStationPlanet(firstStation, out _), Is.False);
            Assert.That(_planet.TryGetStationPlanet(secondStation, out var found), Is.True);
            Assert.That(found.Owner, Is.EqualTo(second.Owner));
        }
    }

    [Test]
    [RunOnSide(Side.Server)]
    public void SecondStationSharesThePlanet()
    {
        var mapId = CreateLobbyMap();
        var first = CreatePlanet(Station, CreateHull(mapId, Hull.BottomLeft));
        var firstStation = first.Comp.Station;
        var second = CreatePlanet(OtherStation, CreateHull(mapId, new Vector2(40, 10)));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(second.Owner, Is.EqualTo(first.Owner));
            Assert.That(second.Comp.Station, Is.EqualTo(firstStation));
            Assert.That(second.Comp.Seed, Is.EqualTo(Seed));
            Assert.That(second.Comp.Bounds, Is.EqualTo(Hull));

            // ShuttleSystem настраивает полёты заново для каждой станции, в том числе для второй на той же карте
            Assert.That(SComp<FTLDestinationComponent>(second).BeaconsOnly, Is.True);
        }
    }

    /// <summary>
    /// Корпус с доком на южной стороне и пристыкованный к нему снизу шаттл.
    /// </summary>
    private (Entity<MapGridComponent> Hull, Entity<MapGridComponent> Shuttle, EntityUid HullDock, EntityUid ShuttleDock)
        CreateDockedPair(MapId mapId, Vector2 position, Angle rotation)
    {
        var hull = CreateHull(mapId, position, rotation);
        var shuttle = CreateHull(mapId, position + rotation.RotateVec(ShuttleOffset), rotation, size: 3);

        // Без поворота док смотрит на юг
        var hullDock = SEntMan.SpawnAttachedTo("AirlockShuttle", new EntityCoordinates(hull, 2.5f, 0.5f));
        var shuttleDock = SEntMan.SpawnAttachedTo(
            "AirlockShuttle",
            new EntityCoordinates(shuttle, 1.5f, 2.5f),
            rotation: Angle.FromDegrees(180));

        _docking.Dock(SEntity<DockingComponent>(hullDock), SEntity<DockingComponent>(shuttleDock));
        return (hull, shuttle, hullDock, shuttleDock);
    }

    private void AssertDocked(EntityUid first, EntityUid second)
    {
        var firstXform = SComp<TransformComponent>(first);
        var secondXform = SComp<TransformComponent>(second);
        var distance = _transform.GetWorldPosition(firstXform) - _transform.GetWorldPosition(secondXform);

        Assert.That(SComp<DockingComponent>(first).DockedWith, Is.EqualTo(second));
        Assert.That(SComp<DockingComponent>(second).DockedWith, Is.EqualTo(first));
        Assert.That(distance.Length(), Is.EqualTo(1f).Within(0.01f), "The docks are not next to each other");

        foreach (var grid in new[] { firstXform.GridUid, secondXform.GridUid })
        {
            Assert.That(STryComp<JointComponent>(grid, out var joints) && joints.JointCount == 1, Is.True,
                "The grids are not held together");
        }
    }

    private void AssertMapState(EntityUid map, bool initialized, bool paused)
    {
        Assert.That(
            (_map.IsInitialized(map), _map.IsPaused(map)),
            Is.EqualTo((initialized, paused)),
            "Initialized, paused");
    }

    private static void AssertOnWholeTiles(string name, TransformComponent xform)
    {
        var position = xform.LocalPosition;
        var rotation = xform.LocalRotation;

        Assert.That((position - position.Rounded()).Length(), Is.LessThan(0.001f), $"{name} stands at {position}");
        Assert.That(
            rotation.EqualsApprox(rotation.RoundToCardinalAngle(), 0.001),
            Is.True,
            $"{name} is turned by {rotation}");
        Assert.That(position.Length() > 0.5f || !rotation.EqualsApprox(Angle.Zero, 0.001), Is.True,
            $"{name} shares axes with the map, so lava would burn people inside");
    }

    private bool IsPreloaded(Entity<PlanetComponent> planet)
    {
        return _biome.IsAreaLoaded((planet.Owner, SComp<BiomeComponent>(planet)), Hull.Enlarged(PreloadRange));
    }

    private void AssertBareUnderHull(Entity<PlanetComponent> planet)
    {
        var ground = SEntity<MapGridComponent>(planet);

        using (Assert.EnterMultipleScope())
        {
            for (var x = Hull.Left; x < Hull.Right; x++)
            {
                for (var y = Hull.Bottom; y < Hull.Top; y++)
                {
                    var tile = new Vector2i(x, y);
                    Assert.That(_map.GetTileRef(ground, tile).Tile.IsEmpty, Is.False, $"There is no ground at {tile}");
                    Assert.That(
                        _map.GetAnchoredEntities(ground, tile),
                        Is.Empty,
                        $"A rock stands in the hull at {tile}");
                }
            }

            // Соседнего тайла корпус касается, а дальше начинаются скалы
            Assert.That(_map.GetAnchoredEntities(ground, new Vector2i(Hull.Right + 2, Hull.Bottom)), Is.Not.Empty);
        }
    }

    private (string? Zone, string Ground) GetZoneAndGround(Entity<PlanetComponent> planet, Vector2i tile)
    {
        Assert.That(_biome.TryGetBiomeTile(planet, SComp<MapGridComponent>(planet), tile, out var ground), Is.True);
        return (_planet.GetZone(planet, tile + Vector2Helpers.Half), _tileDefs[ground!.Value.TypeId].ID);
    }
}
