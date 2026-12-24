#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server._Sunrise.Missions;
using Content.Server._Sunrise.Missions.Rewards;
using Content.Server._Sunrise.Parallax;
using Content.Server._Sunrise.Planets;
using Content.Server._Sunrise.Planets.Components;
using Content.Server._Sunrise.Planets.Population;
using Content.Server._Sunrise.Weather;
using Content.Server.Parallax;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Parallax.Biomes;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._Sunrise.Planets;

/// <summary>
/// Где, когда и сколько животных появляется на поверхности.
/// </summary>
[TestOf(typeof(PlanetPopulationSystem))]
public sealed class PlanetPopulationTest : PlanetFixture
{
    private const string Station = "SunrisePlanetPopulationTestStation";
    private const string Mob = "SunrisePlanetPopulationTestMob";
    private const string Rock = "SunrisePlanetPopulationTestRock";
    private const string Poi = "SunrisePlanetPopulationTestPoi";
    private const string Ghost = "MobObserver";
    private const string Lavaland = "SunriseLavaland";

    private const string Near = "Near";
    private const string Far = "Far";
    private const int NearTarget = 6;
    private const int FarTarget = 10;

    private const float ZoneBorder = 25f;
    private const float Range = 100f;
    private const float Spacing = 6f;
    private const float PlayerDistance = 10f;
    private const float PoiRadius = 6f;

    // Скалами заросла примерно половина земли.
    [TestPrototypes]
    private static readonly string Prototypes = $@"
- type: entity
  id: {Mob}
  components:
  - type: MobState

- type: entity
  id: {Rock}
  components:
  - type: Transform
    anchored: true

- type: entityTable
  id: SunrisePlanetPopulationTestTable
  table:
    id: {Mob}

- type: biomeTemplate
  id: SunrisePlanetPopulationTestCaves
  layers:
  - !type:BiomeTileLayer
    threshold: -1
    tile: FloorBasalt
  - !type:BiomeEntityLayer
    threshold: 0
    noise:
      seed: 1
      frequency: 0.1
    allowedTiles:
    - FloorBasalt
    entities:
    - {Rock}

- type: planetPoi
  id: {Poi}
  source: !type:EntityPoiSource
    prototype: {Rock}
  radius: {PoiRadius}
  minDistance: 0
  maxDistance: {ZoneBorder}

- type: planetProfile
  id: SunrisePlanetPopulationTestPlanet
  name: sunrise-planets-lavaland-name
  range: {Range}
  preloadRange: 8
  zones:
  - id: {Near}
    maxDistance: {ZoneBorder}
    biome: SunrisePlanetPopulationTestCaves
  - id: {Far}
    biome: SunrisePlanetPopulationTestCaves
  atmosphere:
    volume: 2500
  pois:
  - poi: {Poi}
  components:
  - type: PlanetPopulation
    refillShare: 0.5
    spawnInterval: 0
    playerDistance: {PlayerDistance}
    zones:
      {Near}:
        table: SunrisePlanetPopulationTestTable
        target: {NearTarget}
        spacing: {Spacing}
      {Far}:
        table: SunrisePlanetPopulationTestTable
        target: {FarTarget}
        spacing: {Spacing}

- type: entity
  id: {Station}
  parent: BaseStation
  components:
  - type: StationPlanet
    profile: SunrisePlanetPopulationTestPlanet
    seed: 7
";

    [SidedDependency(Side.Server)] private readonly BiomeSystem _biome = default!;
    [SidedDependency(Side.Server)] private readonly MobStateSystem _mobState = default!;
    [SidedDependency(Side.Server)] private readonly PlanetSystem _planet = default!;
    [SidedDependency(Side.Server)] private readonly SharedContainerSystem _container = default!;
    [SidedDependency(Side.Server)] private readonly SharedMapSystem _map = default!;
    [SidedDependency(Side.Server)] private readonly SharedTransformSystem _transform = default!;

    [Test]
    public async Task AnimalsKeepTheirDistance()
    {
        var planet = await StartPlanet();
        var player = await AddPlayer(planet);
        await WaitUntilSettled(planet);

        // Лишние животные появились бы сразу вслед за последним.
        await Server.WaitRunTicks(30);

        await Server.WaitAssertion(() =>
        {
            var animals = GetAnimals(planet);
            var playerPosition = _transform.GetWorldPosition(player);
            var poiPosition = planet.Comp.Pois.Single().Tile + Vector2Helpers.Half;

            using (Assert.EnterMultipleScope())
            {
                Assert.That(GetAnimals(planet, Near), Has.Count.EqualTo(NearTarget));
                Assert.That(GetAnimals(planet, Far), Has.Count.EqualTo(FarTarget));

                for (var i = 0; i < animals.Count; i++)
                {
                    var zone = animals[i].Comp.Zone;
                    var position = _transform.GetWorldPosition(animals[i]);

                    Assert.That(_planet.GetStationDistance(planet, position),
                        zone == Near ? Is.InRange(0f, ZoneBorder) : Is.InRange(ZoneBorder, Range), zone);
                    Assert.That(Vector2.Distance(position, playerPosition), Is.GreaterThanOrEqualTo(PlayerDistance));
                    Assert.That(Vector2.Distance(position, poiPosition), Is.GreaterThan(PoiRadius));

                    for (var j = 0; j < i; j++)
                    {
                        var other = _transform.GetWorldPosition(animals[j]);
                        Assert.That(Vector2.Distance(position, other), Is.GreaterThanOrEqualTo(Spacing));
                    }
                }
            }
        });
    }

    [Test]
    public async Task AnimalsWaitForTheFirstMiner()
    {
        var visited = await StartPlanet();
        var deserted = await StartPlanet();
        await AddPlayer(visited);
        await AddPlayer(deserted, Ghost);

        await WaitUntilSettled(visited);
        await Server.WaitAssertion(() => Assert.That(GetAnimals(deserted), Is.Empty, "There is nobody to meet them"));

        await AddPlayer(deserted);
        await WaitUntilSettled(deserted);
    }

    [Test]
    public async Task AnimalStaysWhereTheLandIsNotLoadedYet()
    {
        var planet = await StartPlanet();
        await AddPlayer(planet);
        await WaitUntilSettled(planet);

        var distant = new List<(EntityUid Animal, Vector2i Tile)>();
        await Server.WaitAssertion(() =>
        {
            foreach (var animal in GetAnimals(planet, Far))
            {
                var tile = _transform.GetWorldPosition(animal).Floored();
                if (!IsLoaded(planet, tile))
                    distant.Add((animal, tile));
            }

            Assert.That(distant, Is.Not.Empty, "All the land is loaded already");

            // Землю под ними загрузил бы и подошедший игрок
            var streaming = SEntity<BiomeStreamingComponent>(planet);
            distant.ForEach(entry => _biome.PinArea(streaming, new Box2i(entry.Tile, entry.Tile + Vector2i.One)));
        });

        await PoolManager.WaitUntil(Server, () => distant.TrueForAll(entry => IsLoaded(planet, entry.Tile)));

        await Server.WaitAssertion(() =>
        {
            var ground = SEntity<MapGridComponent>(planet);
            using (Assert.EnterMultipleScope())
            {
                foreach (var (animal, tile) in distant)
                {
                    Assert.That(SComp<TransformComponent>(animal).ParentUid, Is.EqualTo(planet.Owner));
                    Assert.That(_transform.GetWorldPosition(animal).Floored(), Is.EqualTo(tile));
                    Assert.That(_map.GetTileRef(ground, tile).Tile.IsEmpty, Is.False, $"There is no ground at {tile}");
                    Assert.That(
                        _map.GetAnchoredEntities(ground, tile).ToList(),
                        Is.Empty,
                        $"A rock buried the animal at {tile}");
                }
            }
        });
    }

    [Test]
    public async Task NobodyAppearsUnderAShuttle()
    {
        var planet = await StartPlanet();

        // Днище накрывает ближнюю зону целиком
        await Server.WaitPost(() => CreateHull(SComp<MapComponent>(planet).MapId, new Vector2(-20f, -20f), size: 65));

        await AddPlayer(planet);
        await PoolManager.WaitUntil(Server, () => GetAnimals(planet, Far).Count == FarTarget);
        await Server.WaitRunTicks(10);

        await Server.WaitAssertion(() => Assert.That(GetAnimals(planet, Near), Is.Empty));
    }

    [Test]
    public async Task StormReturnsOnlySomeOfTheLost()
    {
        var planet = await StartPlanet();
        await AddPlayer(planet);
        await WaitUntilSettled(planet);

        await Server.WaitAssertion(() =>
        {
            var lost = GetAnimals(planet, Near);
            _mobState.ChangeMobState(lost[0], MobState.Dead);
            _mobState.ChangeMobState(lost[1], MobState.Dead);

            var cage = _container.EnsureContainer<Container>(
                SSpawnAtPosition(null, new EntityCoordinates(planet, Hull.Center)),
                "cage");
            Assert.That(_container.Insert(lost[2].Owner, cage), Is.True);
            Assert.That(_container.Insert(lost[3].Owner, cage), Is.True);

            SDeleteNow(lost[4]);
            SDeleteNow(lost[5]);

            ChangeWeather(planet, WeatherStage.Active, false);
            ChangeWeather(planet, WeatherStage.Warning, true);
        });

        await Server.WaitRunTicks(30);
        await Server.WaitAssertion(() =>
        {
            Assert.That(GetAnimals(planet, Near), Is.Empty, "Only a dangerous storm brings animals back");
            ChangeWeather(planet, WeatherStage.Active, true);
        });

        await Server.WaitRunTicks(30);
        await Server.WaitAssertion(() =>
        {
            Assert.That(GetAnimals(planet, Near), Has.Count.EqualTo(NearTarget / 2));
            Assert.That(GetAnimals(planet, Far), Has.Count.EqualTo(FarTarget), "Nobody was missing there");
        });
    }

    [Test]
    [TestOf(typeof(SuppressPopulationReward))]
    public async Task RewardKeepsNewAnimalsAway()
    {
        var planet = await StartPlanet();
        await Server.WaitPost(() =>
        {
            Reward(planet, ZoneBorder, 6);

            // Маленькая передышка не отменяет большую
            Reward(planet, 1f, 1);
        });

        await AddPlayer(planet);
        await PoolManager.WaitUntil(Server, () => GetAnimals(planet, Far).Count == FarTarget);

        await RunStorm(planet, 2);
        await Server.WaitAssertion(() => Assert.That(GetAnimals(planet, Near), Is.Empty));

        await RunStorm(planet, 4);
        await Server.WaitAssertion(() =>
            Assert.That(GetAnimals(planet, Near), Has.Count.EqualTo(NearTarget / 2), "The respite never ends"));
    }

    /// <summary>
    /// Опечатка в имени зоны молча оставила бы её пустой.
    /// </summary>
    [Test]
    [RunOnSide(Side.Server)]
    public void LavalandPopulatesItsOwnZones()
    {
        var profile = SProtoMan.Index<PlanetProfilePrototype>(Lavaland);
        Assert.That(
            profile.Components.TryGetComponent<PlanetPopulationComponent>(SEntMan.ComponentFactory, out var population),
            Is.True);
        Assert.That(profile.Zones.Select(zone => zone.ID), Is.SupersetOf(population!.Zones.Keys));
    }

    /// <summary>
    /// Планета, на которой уже идёт время, но ещё никого нет.
    /// </summary>
    private async Task<Entity<PlanetComponent>> StartPlanet()
    {
        Entity<PlanetComponent> planet = default;
        await Server.WaitAssertion(() =>
        {
            planet = CreatePlanet(Station);
            _map.InitializeMap(planet.Owner);
        });

        return planet;
    }

    /// <summary>
    /// Ставит игрока посреди корпуса станции.
    /// </summary>
    private async Task<EntityUid> AddPlayer(Entity<PlanetComponent> planet, string prototype = Mob)
    {
        var session = await Server.AddDummySession();
        var player = EntityUid.Invalid;

        await Server.WaitAssertion(() =>
        {
            player = SSpawnAtPosition(prototype, new EntityCoordinates(planet, Hull.Center));
            Assert.That(Server.PlayerMan.SetAttachedEntity(session, player), Is.True);
        });

        return player;
    }

    private async Task WaitUntilSettled(Entity<PlanetComponent> planet)
    {
        await PoolManager.WaitUntil(Server, () => GetAnimals(planet).Count == NearTarget + FarTarget);
    }

    /// <summary>
    /// Ждёт несколько секунд, начинает опасную бурю и даёт вернувшимся животным появиться.
    /// </summary>
    private async Task RunStorm(Entity<PlanetComponent> planet, float delay)
    {
        await Server.WaitRunTicks(Pair.SecondsToTicks(delay));
        await Server.WaitPost(() => ChangeWeather(planet, WeatherStage.Active, true));
        await Server.WaitRunTicks(15);
    }

    private void ChangeWeather(EntityUid planet, WeatherStage stage, bool hazardous)
    {
        var ev = new WeatherStageChangedEvent(planet, stage, hazardous);
        SEntMan.EventBus.RaiseLocalEvent(planet, ref ev);
    }

    private void Reward(Entity<PlanetComponent> planet, float distance, int seconds)
    {
        var reward = new SuppressPopulationReward { Distance = distance, Duration = TimeSpan.FromSeconds(seconds) };
        reward.Apply(new StationMissionRewardArgs(planet.Comp.Station!.Value, Array.Empty<EntityUid>(), SEntMan));
    }

    private bool IsLoaded(EntityUid planet, Vector2i tile)
    {
        return _biome.IsAreaLoaded(SEntity<BiomeComponent>(planet), new Box2i(tile, tile + Vector2i.One));
    }

    /// <summary>
    /// Животные, которых планета считает своими.
    /// </summary>
    private List<Entity<PlanetAnimalComponent>> GetAnimals(EntityUid planet, string? zone = null)
    {
        return SEntMan.AllEntities<PlanetAnimalComponent>()
            .Where(animal => animal.Comp.Map == planet && (zone == null || animal.Comp.Zone == zone))
            .ToList();
    }
}
