#nullable enable
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server._Sunrise.Weather;
using Content.Server.Weather;
using Content.Shared._Sunrise.SunriseCCVars;
using Content.Shared.Damage.Systems;
using Content.Shared.FixedPoint;
using Content.Shared.Inventory;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Sunrise.Weather;

/// <summary>
/// Кого и насколько сильно ранит опасная погода.
/// </summary>
[TestOf(typeof(WeatherHazardSystem))]
public sealed class WeatherHazardTest : GameTest
{
    private static readonly EntProtoId AshStorm = "SunriseWeatherAshStorm";
    private static readonly EntProtoId FireSuit = "ClothingOuterSuitFire";
    private static readonly EntProtoId FireHelmet = "ClothingHeadHelmetFire";
    private const string Victim = "SunriseWeatherHazardTestVictim";

    private static readonly Vector2i GroundCell = new(5, 5);

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  id: SunriseWeatherHazardTestVictim
  components:
  - type: Inventory
  - type: ContainerContainer
  - type: Damageable
  - type: Injurable
    damageContainer: Biological
  - type: MobState
  - type: MobThresholds
    thresholds:
      0: Alive
      100: Critical
      200: Dead

- type: entity
  id: SunriseWeatherHazardTestStormSchedule
  components:
  - type: WeatherSchedule
    entries:
    - warning:
        weather: WeatherAshfallLight
        duration: 16
      active:
        weather: SunriseWeatherAshStorm
        duration: { min: 30, max: 30 }

- type: entity
  id: SunriseWeatherHazardTestHarmlessSchedule
  components:
  - type: WeatherSchedule
    entries:
    - warning:
        weather: WeatherAshfallLight
        duration: 16
      active:
        weather: WeatherAshfall
        duration: { min: 30, max: 30 }
";

    [SidedDependency(Side.Server)] private readonly ITileDefinitionManager _tileDefs = default!;
    [SidedDependency(Side.Server)] private readonly DamageableSystem _damageable = default!;
    [SidedDependency(Side.Server)] private readonly InventorySystem _inventory = default!;
    [SidedDependency(Side.Server)] private readonly MobStateSystem _mobState = default!;
    [SidedDependency(Side.Server)] private readonly SharedContainerSystem _container = default!;
    [SidedDependency(Side.Server)] private readonly SharedMapSystem _map = default!;
    [SidedDependency(Side.Server)] private readonly WeatherScheduleSystem _schedule = default!;
    [SidedDependency(Side.Server)] private readonly WeatherSystem _weather = default!;

    public override PoolSettings PoolSettings => PsDisconnected;

    [Test]
    public async Task HurtsOnlyLivingPlayersUnderOpenSky()
    {
        var (map, hull, ground) = await CreatePlanet();
        var sessions = await Server.AddDummySessions(4);
        EntityUid outside = default, inside = default, hidden = default, dead = default, npc = default;

        await Server.WaitAssertion(() =>
        {
            outside = SpawnVictim(ground, sessions[0]);
            inside = SpawnVictim(hull, sessions[1]);
            hidden = SpawnVictim(ground, sessions[2]);
            dead = SpawnVictim(ground, sessions[3]);
            npc = SpawnVictim(ground, null);

            var locker = _container.EnsureContainer<Container>(SSpawnAtPosition(null, ground), "storage");
            Assert.That(_container.Insert(hidden, locker), Is.True);
            _mobState.ChangeMobState(dead, MobState.Dead);

            Assert.That(_weather.TryAddWeather(map, AshStorm, out _), Is.True);
        });

        await RunSeconds(20);

        await Server.WaitAssertion(() =>
        {
            using (Assert.EnterMultipleScope())
            {
                Assert.That(GetDamage(outside), Is.GreaterThan(FixedPoint2.Zero), "Outside");
                Assert.That(GetDamage(inside), Is.EqualTo(FixedPoint2.Zero), "Inside the hull");
                Assert.That(GetDamage(hidden), Is.EqualTo(FixedPoint2.Zero), "In a container");
                Assert.That(GetDamage(dead), Is.EqualTo(FixedPoint2.Zero), "Dead");
                Assert.That(GetDamage(npc), Is.EqualTo(FixedPoint2.Zero), "Without a player");
            }
        });
    }

    [TestCase("SunriseWeatherHazardTestStormSchedule", true)]
    [TestCase("SunriseWeatherHazardTestHarmlessSchedule", false)]
    public async Task OnlyHazardousEntryHurts(string schedule, bool hurts)
    {
        var (map, _, ground) = await CreatePlanet();
        var session = await Server.AddDummySession();
        EntityUid player = default;

        await Server.WaitAssertion(() =>
        {
            player = SpawnVictim(ground, session);
            SEntMan.AddComponents(map, SProtoMan.Index<EntityPrototype>(schedule), removeExisting: false);
            Assert.That(_schedule.TryStart(map), Is.True);
        });

        await RunSeconds(15);
        await Server.WaitAssertion(() =>
            Assert.That(GetDamage(player), Is.EqualTo(FixedPoint2.Zero), "The warning is already dangerous"));

        await RunSeconds(31);
        await Server.WaitAssertion(() =>
            Assert.That(GetDamage(player) > FixedPoint2.Zero, Is.EqualTo(hurts)));
    }

    [Test]
    public async Task DamageGrowsWithTheStorm()
    {
        await OverrideCVar(Side.Server, SunriseCCVars.DamageNegativeVariance, 0f);

        var (map, _, ground) = await CreatePlanet();
        var session = await Server.AddDummySession();
        EntityUid player = default;
        FixedPoint2 weak = default, before = default, full = default;

        await Server.WaitAssertion(() =>
        {
            player = SpawnVictim(ground, session);
            Assert.That(_weather.TryAddWeather(map, AshStorm, out _), Is.True);
        });

        await RunSeconds(7);
        await Server.WaitPost(() => weak = GetDamage(player));

        await RunSeconds(10);
        await Server.WaitPost(() => before = GetDamage(player));

        // Буря уже в полной силе, поэтому за те же 7 секунд урона намного больше
        await RunSeconds(7);
        await Server.WaitPost(() => full = GetDamage(player) - before);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(weak, Is.GreaterThan(FixedPoint2.Zero));
            Assert.That(full, Is.GreaterThan(weak * 2));
        }
    }

    [Test]
    public async Task UnprotectedPlayerFallsInAboutTwentyFiveSeconds()
    {
        var (map, _, ground) = await CreatePlanet();
        var session = await Server.AddDummySession();
        EntityUid player = default;

        await Server.WaitAssertion(() => Assert.That(_weather.TryAddWeather(map, AshStorm, out _), Is.True));
        await RunSeconds(16);
        await Server.WaitAssertion(() => player = SpawnVictim(ground, session));

        var seconds = 0;
        var fallen = false;
        while (!fallen && seconds < 60)
        {
            await RunSeconds(1);
            seconds++;
            await Server.WaitPost(() => fallen = _mobState.IsCritical(player));
        }

        Assert.That(seconds, Is.InRange(20, 30));
    }

    [Test]
    public async Task FireSuitSavesCompletelyOnlyWithHelmet()
    {
        var (map, _, ground) = await CreatePlanet();
        var sessions = await Server.AddDummySessions(3);
        EntityUid bare = default, suited = default, covered = default;

        await Server.WaitAssertion(() =>
        {
            bare = SpawnVictim(ground, sessions[0]);
            suited = SpawnVictim(ground, sessions[1]);
            covered = SpawnVictim(ground, sessions[2]);

            Equip(suited, "outerClothing", FireSuit);
            Equip(covered, "outerClothing", FireSuit);
            Equip(covered, "head", FireHelmet);

            Assert.That(_weather.TryAddWeather(map, AshStorm, out _), Is.True);
        });

        await RunSeconds(25);

        await Server.WaitAssertion(() =>
        {
            using (Assert.EnterMultipleScope())
            {
                Assert.That(GetDamage(suited), Is.GreaterThan(FixedPoint2.Zero));
                Assert.That(GetDamage(suited) * 3, Is.LessThan(GetDamage(bare)));
                Assert.That(GetDamage(covered), Is.EqualTo(FixedPoint2.Zero));
            }
        });
    }

    /// <summary>
    /// Карта с землёй, на которой стоит корпус из одной клетки.
    /// </summary>
    private async Task<(EntityUid Map, EntityCoordinates Hull, EntityCoordinates Ground)> CreatePlanet()
    {
        var map = await Pair.CreateTestMap();
        EntityCoordinates hull = default, ground = default;

        await Server.WaitPost(() =>
        {
            var grid = SEntMan.EnsureComponent<MapGridComponent>(map.MapUid);
            _map.SetTile(map.MapUid, grid, GroundCell, new Tile(_tileDefs["FloorBasalt"].TileId));
            ground = _map.GridTileToLocal(map.MapUid, grid, GroundCell);
            hull = _map.GridTileToLocal(map.Grid, map.Grid.Comp, Vector2i.Zero);
        });

        return (map.MapUid, hull, ground);
    }

    private EntityUid SpawnVictim(EntityCoordinates coordinates, ICommonSession? session)
    {
        var victim = SSpawnAtPosition(Victim, coordinates);
        if (session != null)
            Assert.That(Server.PlayerMan.SetAttachedEntity(session, victim), Is.True);

        return victim;
    }

    private void Equip(EntityUid mob, string slot, EntProtoId item)
    {
        Assert.That(
            _inventory.SpawnItemInSlot(mob, slot, item, silent: true, force: true),
            Is.True,
            $"Could not put {item} into {slot}");
    }

    private FixedPoint2 GetDamage(EntityUid uid)
    {
        return _damageable.GetTotalDamage(uid);
    }
}
