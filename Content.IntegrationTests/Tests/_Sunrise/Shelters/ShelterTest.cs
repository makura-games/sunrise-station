#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.IntegrationTests.Tests._Sunrise.Helpers;
using Content.Server._Sunrise.LifeSupport;
using Content.Server._Sunrise.Parallax;
using Content.Server._Sunrise.Planets.Components;
using Content.Server._Sunrise.Shelters;
using Content.Server.Body.Systems;
using Content.Server.Parallax;
using Content.Server.Weather;
using Content.Shared.Interaction;
using Content.Shared.Maps;
using Content.Shared.Parallax.Biomes;
using Content.Shared.Physics;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._Sunrise.Shelters;

/// <summary>
/// Капсула-убежище на планете: что становится с землёй под ней, что укрывает людей внутри и где её не раскрыть.
/// </summary>
[TestOf(typeof(LifeSupportSystem))]
public sealed class ShelterTest : PlanetGearFixture
{
    private const string Station = "SunriseShelterTestStation";
    private const string Capsule = "SunriseShelterCapsule";
    private const string LifeSupport = "SunriseLifeSupportUnit";
    private const string Rock = "WallRock";
    private const string Lava = "FloorLavaEntity";
    private const int PoiRadius = 4;

    /// <summary>
    /// Сколько тайлов во все стороны от владельца капсулы смотрит тест. Убежище меньше.
    /// </summary>
    private const int LandRadius = 4;

    private static readonly Vector2i[] Directions = [Vector2i.Up, Vector2i.Down, Vector2i.Left, Vector2i.Right];

    // Вокруг станции кольцо сплошной скалы, за ним кольцо лавы, а дальше ровная земля с одной точкой интереса.
    [TestPrototypes]
    private static readonly string Prototypes = $@"
- type: biomeTemplate
  id: SunriseShelterTestRock
  layers:
  - !type:BiomeTileLayer
    threshold: -1
    tile: {NaturalFloor}
  - !type:BiomeEntityLayer
    threshold: -1
    allowedTiles:
    - {NaturalFloor}
    entities:
    - {Rock}

- type: biomeTemplate
  id: SunriseShelterTestLava
  layers:
  - !type:BiomeTileLayer
    threshold: -1
    tile: {NaturalFloor}
  - !type:BiomeEntityLayer
    threshold: -1
    allowedTiles:
    - {NaturalFloor}
    entities:
    - {Lava}

- type: planetPoi
  id: SunriseShelterTestPoi
  source: !type:EntityPoiSource
    prototype: Table
  radius: {PoiRadius}
  minDistance: 50
  maxDistance: 70

- type: planetProfile
  id: SunriseShelterTestPlanet
  name: sunrise-planets-lavaland-name
  range: 100
  preloadRange: 8
  zones:
  - id: Rock
    maxDistance: 20
    biome: SunriseShelterTestRock
  - id: Lava
    maxDistance: 40
    biome: SunriseShelterTestLava
  - id: Plain
    biome: {PlainBiome}
  atmosphere:
    volume: 2500
    temperature: 293.15
    moles:
      CarbonDioxide: 40
  pois:
  - poi: SunriseShelterTestPoi

- type: entity
  id: {Station}
  parent: BaseStation
  components:
  - type: StationPlanet
    profile: SunriseShelterTestPlanet
";

    [SidedDependency(Side.Server)] private readonly ITileDefinitionManager _tileDefs = default!;
    [SidedDependency(Side.Server)] private readonly BiomeSystem _biome = default!;
    [SidedDependency(Side.Server)] private readonly RespiratorSystem _respirator = default!;
    [SidedDependency(Side.Server)] private readonly SharedInteractionSystem _interaction = default!;
    [SidedDependency(Side.Server)] private readonly SharedMapSystem _map = default!;
    [SidedDependency(Side.Server)] private readonly SharedTransformSystem _transform = default!;
    [SidedDependency(Side.Server)] private readonly TurfSystem _turf = default!;
    [SidedDependency(Side.Server)] private readonly WeatherSystem _weather = default!;

    [TestCase(24, Rock)]
    [TestCase(45, Lava)]
    public async Task ShelterReplacesTheLand(int x, string terrain)
    {
        var site = new Vector2i(x, 12);
        var planet = await StartPlanet();
        EntityUid owner = default;
        EntityUid capsule = default;
        var delay = TimeSpan.Zero;

        await LoadLand(planet, site);
        await Server.WaitAssertion(() =>
        {
            // Там, где стоит владелец, уже расчищено
            SDeleteNow(GetTerrain(planet, site, terrain).Single());
            (owner, capsule) = UseCapsule(planet, site);
            delay = SComp<LayoutCapsuleComponent>(capsule).Delay;
        });

        await Server.WaitRunTicks(Pair.SecondsToTicks((float) delay.TotalSeconds + 0.5f));

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.Deleted(capsule), Is.True, "The capsule did not open");

            var ground = SEntity<MapGridComponent>(planet);
            var room = GetRoom(ground, site);
            Assert.That(room, Is.Not.Empty);

            using (Assert.EnterMultipleScope())
            {
                foreach (var tile in GetLand(site))
                {
                    Assert.That(GetTerrain(planet, tile, terrain).Any(), Is.EqualTo(IsNatural(ground, tile)),
                        $"{terrain} must stay everywhere but under the shelter, see {tile - site}");
                }

                foreach (var tile in room)
                {
                    Assert.That(IsUnderOpenSky(ground, tile), Is.False, $"A storm gets in at {tile - site}");
                    Assert.That(CanBreathe(owner, planet, tile), Is.True, $"There is no air at {tile - site}");
                }

                var doorstep = GetLand(site).Single(tile => !IsNatural(ground, tile) && IsUnderOpenSky(ground, tile));
                Assert.That(CanBreathe(owner, planet, doorstep), Is.False, "The air must stay under the roof");
            }

            SDeleteNow(Find(planet, LifeSupport).Single());
            Assert.That(CanBreathe(owner, planet, site), Is.False, "The air must come from the unit");
        });
    }

    [Test]
    [TestOf(typeof(LayoutCapsuleSystem))]
    public async Task PoiKeepsItsSite()
    {
        var planet = await StartPlanet();
        await PoolManager.WaitUntil(Server, () => planet.Comp.Pois.Single().Entities.Count > 0, maxTicks: 60);

        // Левая стена убежища стоит в двух тайлах от владельца
        var poi = planet.Comp.Pois.Single();
        var tooClose = poi.Tile + new Vector2i(PoiRadius + 2, 0);
        var farEnough = tooClose + Vector2i.Right;
        await LoadLand(planet, tooClose);

        await Server.WaitAssertion(() =>
        {
            var (owner, refused) = UseCapsule(planet, tooClose);
            Assert.That(IsOpening(refused), Is.False);

            var (_, accepted) = UseCapsule(planet, farEnough);
            Assert.That(IsOpening(accepted), Is.True);

            SDeleteNow(poi.Entities.Single());
            _interaction.UseInHandInteraction(owner, refused);
            Assert.That(IsOpening(refused), Is.True, "There is nothing to protect any more");
        });
    }

    private async Task<Entity<PlanetComponent>> StartPlanet()
    {
        Entity<PlanetComponent> planet = default;
        await Server.WaitAssertion(() => planet = StartPlanet(Station, out _));
        return planet;
    }

    /// <summary>
    /// Загружает землю вокруг площадки, как это сделал бы подошедший игрок.
    /// </summary>
    private async Task LoadLand(Entity<PlanetComponent> planet, Vector2i site)
    {
        var area = new Box2i(site - LandRadius, site + LandRadius + 1);
        await Server.WaitPost(() => _biome.PinArea(SEntity<BiomeStreamingComponent>(planet), area));
        await PoolManager.WaitUntil(
            Server,
            () => _biome.IsAreaLoaded(SEntity<BiomeComponent>(planet), area),
            maxTicks: 60);
    }

    private (EntityUid Owner, EntityUid Capsule) UseCapsule(EntityUid planet, Vector2i tile)
    {
        var owner = SpawnHolder(OnTile(planet, tile), Capsule, out var capsule);
        _interaction.UseInHandInteraction(owner, capsule);
        return (owner, capsule);
    }

    private bool IsOpening(EntityUid capsule)
    {
        return SComp<LayoutCapsuleComponent>(capsule).Warnings.Count > 0;
    }

    private static IEnumerable<Vector2i> GetLand(Vector2i site)
    {
        for (var x = -LandRadius; x <= LandRadius; x++)
        {
            for (var y = -LandRadius; y <= LandRadius; y++)
            {
                yield return site + new Vector2i(x, y);
            }
        }
    }

    /// <summary>
    /// Тайлы, куда можно дойти, не открывая дверь. Если в стенах или крыше дыра, среди них окажется и улица.
    /// </summary>
    private HashSet<Vector2i> GetRoom(Entity<MapGridComponent> ground, Vector2i start)
    {
        var room = new HashSet<Vector2i>();
        var queue = new Queue<Vector2i>();
        queue.Enqueue(start);

        while (queue.TryDequeue(out var tile))
        {
            if (_turf.IsTileBlocked(ground, tile, CollisionGroup.MobMask) ||
                !room.Add(tile) ||
                IsUnderOpenSky(ground, tile))
            {
                continue;
            }

            foreach (var direction in Directions)
            {
                queue.Enqueue(tile + direction);
            }
        }

        return room;
    }

    private IEnumerable<EntityUid> GetTerrain(EntityUid planet, Vector2i tile, string terrain)
    {
        return _map.GetAnchoredEntities(SEntity<MapGridComponent>(planet), tile)
            .Where(uid => SComp<MetaDataComponent>(uid).EntityPrototype?.ID == terrain);
    }

    private bool IsNatural(Entity<MapGridComponent> ground, Vector2i tile)
    {
        return _tileDefs[_map.GetTileRef(ground, tile).Tile.TypeId].ID == NaturalFloor;
    }

    private bool IsUnderOpenSky(Entity<MapGridComponent> ground, Vector2i tile)
    {
        return _weather.CanWeatherAffect((ground, ground.Comp, null), _map.GetTileRef(ground, tile));
    }

    private bool CanBreathe(EntityUid human, EntityUid planet, Vector2i tile)
    {
        _transform.SetCoordinates(human, OnTile(planet, tile));
        return _respirator.CanMetabolizeInhaledAir(human);
    }
}
