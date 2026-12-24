#nullable enable
using System.Linq;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.IntegrationTests.Tests.Helpers;
using Content.Server._Sunrise.Encounters;
using Content.Server.NPC;
using Content.Server.NPC.HTN;
using Content.Server.Storage.EntitySystems;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Vehicle.Systems;
using Content.Shared.Whitelist;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Sunrise.Encounters;

/// <summary>
/// Как бой с боссом начинается, растёт вместе с группой и чем заканчивается.
/// </summary>
[TestOf(typeof(BossEncounterSystem))]
public sealed class BossEncounterTest : BossFixture
{
    private const string Homebody = "SunriseBossTestHomebody";
    private const string BossWithDeathAttack = "SunriseBossTestDeathAttack";
    private const string BodyBag = "BodyBag";
    private const string CardboardBox = "SunriseBossTestCardboardBox";
    private static readonly EntProtoId Wall = "WallSolid";
    private static readonly EntProtoId Rock = "AsteroidRock";

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  id: SunriseBossTestHomebody
  parent: SunriseBossTestBoss
  components:
  - type: BossEncounter
    homeGridOnly: true

- type: tileAttack
  id: SunriseBossTestDeathBurst
  shape: !type:TileAttackSquare
    radius: 3
  windup: 0.5
  damage:
    types:
      Heat: 10

- type: entity
  id: SunriseBossTestDeathAttack
  parent: SunriseBossTestBoss
  components:
  - type: BossEncounter
    deathAttack: SunriseBossTestDeathBurst

- type: entity
  id: SunriseBossTestCardboardBox
  parent: BigBox
  components:
  - type: Vehicle
    requiresHands: false
";

    private sealed class StartedListenerSystem : TestListenerSystem<BossFightStartedEvent>;
    private sealed class ResetListenerSystem : TestListenerSystem<BossFightResetEvent>;
    private sealed class DefeatedListenerSystem : TestListenerSystem<BossDefeatedEvent>;

    [SidedDependency(Side.Server)] private readonly BossEncounterSystem _encounter = default!;
    [SidedDependency(Side.Server)] private readonly DefeatedListenerSystem _defeated = default!;
    [SidedDependency(Side.Server)] private readonly EntityStorageSystem _storage = default!;
    [SidedDependency(Side.Server)] private readonly MobThresholdSystem _threshold = default!;
    [SidedDependency(Side.Server)] private readonly ResetListenerSystem _reset = default!;
    [SidedDependency(Side.Server)] private readonly SharedTransformSystem _transform = default!;
    [SidedDependency(Side.Server)] private readonly StartedListenerSystem _started = default!;
    [SidedDependency(Side.Server)] private readonly VehicleSystem _vehicle = default!;

    [Test]
    public async Task WakesOnlyWhenPlayerComesClose()
    {
        var session = await Server.AddDummySession();
        EntityUid boss = default, player = default;
        await Server.WaitAssertion(() =>
        {
            boss = SpawnBoss(Boss);
            player = SpawnPlayer(session, At(6, 0));
        });

        await RunSeconds(3);
        await Server.WaitAssertion(() =>
        {
            using (Assert.EnterMultipleScope())
            {
                Assert.That(GetState(boss), Is.EqualTo(BossEncounterState.Dormant));
                Assert.That(IsAiEnabled(boss), Is.False, "A sleeping boss wanders off");
            }

            MoveTo(player, 3, 0);
        });

        await RunSeconds(3);
        await Server.WaitAssertion(() =>
        {
            using (Assert.EnterMultipleScope())
            {
                Assert.That(GetState(boss), Is.EqualTo(BossEncounterState.Fighting));
                Assert.That(IsAiEnabled(boss), Is.True);
                Assert.That(GetAiTarget(boss), Is.EqualTo(player));
                Assert.That(_started.Count(boss), Is.EqualTo(1));
            }
        });
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task SleepingBossIsHurtOnlyWithPlayersOnTheArena(bool onArena)
    {
        var session = await Server.AddDummySession();
        await Server.WaitAssertion(() =>
        {
            var boss = SpawnBoss(Boss);
            SpawnPlayer(session, onArena ? At(6, 0) : At(12, 12));
            Hurt(boss, 100);

            var expected = onArena ? BossEncounterState.Waking : BossEncounterState.Dormant;
            using (Assert.EnterMultipleScope())
            {
                Assert.That(GetDamage(boss), Is.EqualTo(onArena ? 100f : 0f));
                Assert.That(GetState(boss), Is.EqualTo(expected));
            }
        });
    }

    // Радиус арены 8, ещё на 2 тайла можно отойти
    [TestCase(7, true)]
    [TestCase(9, true)]
    [TestCase(12, false)]
    public async Task DamageFromAfarDoesNotCount(int distance, bool hurts)
    {
        var (boss, _) = await StartFight(Boss, await Server.AddDummySession());
        await Server.WaitAssertion(() =>
        {
            Hurt(boss, 100, SpawnMob(0, distance));
            Assert.That(GetDamage(boss), Is.EqualTo(hurts ? 100f : 0f));
        });
    }

    [TestCase(Boss, true)]
    [TestCase(Homebody, false)]
    public async Task DamageFromAnotherGridCountsOnlyIfTheBossCanAnswer(string prototype, bool hurts)
    {
        var sessions = await Server.AddDummySessions(2);
        var (boss, _) = await StartFight(prototype, sessions[0]);
        await Server.WaitAssertion(() =>
        {
            LandShuttle(0, 5);
            Hurt(boss, 100, SpawnPlayer(sessions[1], new EntityCoordinates(Shuttle, 0.5f, 0.5f)));
            Assert.That(GetDamage(boss), Is.EqualTo(hurts ? 100f : 0f));
        });
    }

    [Test]
    public async Task FighterAtTheEdgeOfTheArenaStaysTheTarget()
    {
        var (boss, player) = await StartFight(Boss, await Server.AddDummySession());
        await Server.WaitPost(() => MoveTo(player, 9, 0));

        await RunSeconds(1);
        await Server.WaitAssertion(() =>
        {
            Assert.That(
                SComp<BossEncounterComponent>(boss).Target,
                Is.EqualTo(player),
                "The player can still hurt the boss");
            MoveTo(player, 12, 12);
        });

        await RunSeconds(1);
        await Server.WaitAssertion(() =>
        {
            Assert.That(GetState(boss), Is.EqualTo(BossEncounterState.Fighting), "The fight is not over yet");
            Hurt(boss, 100);
            Assert.That(GetDamage(boss), Is.Zero, "The boss has nobody to answer");
        });
    }

    // Картонной коробкой игрок управляет, как мехом, но атаки её не замечают
    [TestCase(BodyBag)]
    [TestCase(CardboardBox)]
    public async Task HiddenPlayerIsOutOfTheFight(string shelter)
    {
        var sessions = await Server.AddDummySessions(2);
        var (boss, hidden) = await StartFight(Boss, sessions[0]);
        EntityUid fighter = default;

        await Server.WaitAssertion(() =>
        {
            fighter = SpawnPlayer(sessions[1], At(0, 3));
            Assert.That(_storage.Insert(hidden, SSpawnAtPosition(shelter, At(3, 0))), Is.True);
        });

        await RunSeconds(1);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SComp<BossEncounterComponent>(boss).Targets, Is.EqualTo(new[] { fighter }));

            Hurt(boss, 100, hidden);
            Assert.That(GetDamage(boss), Is.Zero, "The boss cannot answer");

            MoveTo(fighter, 12, 12);
        });

        await WaitForState(boss, BossEncounterState.Returning);
    }

    [Test]
    public async Task DriverStaysTheTargetButTheAiGoesForTheVehicle()
    {
        var (boss, driver) = await StartFight(Boss, await Server.AddDummySession());
        EntityUid vehicle = default;
        await Server.WaitAssertion(() =>
        {
            vehicle = SSpawnAtPosition(Vehicle, At(3, 0));
            Assert.That(_vehicle.TryEnter(vehicle, driver), Is.True);
        });

        await RunSeconds(1);
        await Server.WaitAssertion(() =>
        {
            using (Assert.EnterMultipleScope())
            {
                Assert.That(SComp<BossEncounterComponent>(boss).Target, Is.EqualTo(driver));
                Assert.That(GetAiTarget(boss), Is.EqualTo(vehicle), "Claws do not reach the driver himself");
            }

            Hurt(boss, 100, driver);
            Assert.That(GetDamage(boss), Is.EqualTo(100f));
            Assert.That(_vehicle.TryExit(vehicle), Is.True);
        });

        await RunSeconds(1);
        await Server.WaitAssertion(() => Assert.That(GetAiTarget(boss), Is.EqualTo(driver), "The vehicle is empty"));
    }

    [Test]
    public async Task HealthGrowsForNewcomersAndIsRestoredAfterTheFight()
    {
        var sessions = await Server.AddDummySessions(2);
        var (boss, first) = await StartFight(Boss, sessions[0]);
        EntityUid second = default;

        await Server.WaitAssertion(() =>
        {
            Assert.That(GetHealth(boss), Is.EqualTo(1000f), "One player");
            Hurt(boss, 500, first);
            second = SpawnPlayer(sessions[1], At(0, 5));
        });

        await RunSeconds(1);
        await Server.WaitAssertion(() =>
        {
            Assert.That(GetHealth(boss), Is.EqualTo(1200f), "The newcomer adds only the remaining half");
            MoveTo(second, 12, 12);
        });

        await RunSeconds(1);
        await Server.WaitAssertion(() =>
        {
            Assert.That(GetHealth(boss), Is.EqualTo(1200f), "It went down when a player left");
            MoveTo(first, 12, 12);
        });

        await WaitForState(boss, BossEncounterState.Dormant);
        await Server.WaitAssertion(() =>
        {
            using (Assert.EnterMultipleScope())
            {
                Assert.That(GetHealth(boss), Is.EqualTo(1000f));
                Assert.That(GetDamage(boss), Is.Zero);
                Assert.That(IsAiEnabled(boss), Is.False);
                Assert.That(_reset.Count(boss), Is.EqualTo(1));
            }
        });
    }

    [Test]
    public async Task ReturnsHomeHealsAndResumesTheFight()
    {
        var (boss, player) = await StartFight(Boss, await Server.AddDummySession());
        await Server.WaitPost(() =>
        {
            Hurt(boss, 400, player);
            MoveTo(boss, 5, 5);
            MoveTo(player, 12, 12);
        });

        await WaitForState(boss, BossEncounterState.Returning);
        await Server.WaitAssertion(() =>
        {
            using (Assert.EnterMultipleScope())
            {
                Assert.That(GetTile(boss), Is.EqualTo(Vector2i.Zero), "Home");
                Assert.That(GetDamage(boss), Is.EqualTo(200f), "Half of the lost health comes back");
                Assert.That(IsAiEnabled(boss), Is.False);
            }

            MoveTo(player, 3, 0);
        });

        await RunSeconds(1);
        await Server.WaitAssertion(() =>
        {
            using (Assert.EnterMultipleScope())
            {
                Assert.That(GetState(boss), Is.EqualTo(BossEncounterState.Fighting));
                Assert.That(IsAiEnabled(boss), Is.True);
                Assert.That(GetDamage(boss), Is.EqualTo(200f));
                Assert.That(_started.Count(boss), Is.EqualTo(1), "It is still the same fight");
            }
        });
    }

    [Test]
    public async Task DoesNotLeaveTheArena()
    {
        var (boss, _) = await StartFight(Boss, await Server.AddDummySession());
        await Server.WaitPost(() => MoveTo(boss, 12, 0));
        await RunSeconds(1);

        await Server.WaitAssertion(() =>
        {
            Assert.That(GetTile(boss), Is.EqualTo(new Vector2i(7, 0)), "The nearest tile inside the arena");
        });
    }

    [TestCase(Boss, true)]
    [TestCase(Homebody, false)]
    public async Task NoticesPlayersOnOtherGridsOnlyIfAllowed(string prototype, bool notices)
    {
        var session = await Server.AddDummySession();
        EntityUid boss = default;
        await Server.WaitAssertion(() =>
        {
            LandShuttle(3, 0);
            boss = SpawnBoss(prototype);
            SpawnPlayer(session, new EntityCoordinates(Shuttle, 0.5f, 0.5f));
        });

        await RunSeconds(3);
        var expected = notices ? BossEncounterState.Fighting : BossEncounterState.Dormant;
        await Server.WaitAssertion(() => Assert.That(GetState(boss), Is.EqualTo(expected)));
    }

    [Test]
    public async Task DefeatIsReportedWithEveryParticipant()
    {
        var sessions = await Server.AddDummySessions(3);
        var (boss, first) = await StartFight(Boss, sessions[0]);

        await Server.WaitAssertion(() =>
        {
            // За краем арены, но достаточно близко, чтобы ранить: участником его делает только сам удар
            var shooter = SpawnPlayer(sessions[1], At(0, 9));
            SpawnPlayer(sessions[2], At(-12, 12));
            Hurt(boss, 2000, shooter);

            var defeats = _defeated.GetEvents(boss).ToList();
            Assert.That(defeats, Has.Count.EqualTo(1));
            using (Assert.EnterMultipleScope())
            {
                Assert.That(defeats[0].Participants, Is.EquivalentTo(new[] { first, shooter }));
                Assert.That(GetState(boss), Is.EqualTo(BossEncounterState.Dormant));
                Assert.That(IsAiEnabled(boss), Is.False);
            }
        });
    }

    [Test]
    public async Task DeathAttackOutlivesTheBody()
    {
        var (boss, player) = await StartFight(BossWithDeathAttack, await Server.AddDummySession());
        await Server.WaitPost(() =>
        {
            Hurt(boss, 1000, player);
            SDeleteNow(boss);
        });

        await RunSeconds(1);

        await Server.WaitAssertion(() => Assert.That(GetDamage(player), Is.EqualTo(10f)));
    }

    [Test]
    public async Task FreeTileIsClearOfWallsAndForeignGrids()
    {
        await Server.WaitAssertion(() =>
        {
            var boss = SEntity<BossEncounterComponent>(SpawnBoss(Boss));
            var gatherable = new EntityWhitelist { Components = ["Gatherable"] };

            SSpawnAtPosition(Wall, At(4, 0));
            SSpawnAtPosition(Rock, At(-4, 0));
            LandShuttle(0, 4);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(GetShift(boss, 2, 2), Is.Zero, "Nothing in the way");
                Assert.That(GetShift(boss, 4, 0), Is.EqualTo(1f), "Next to the wall");
                Assert.That(GetShift(boss, 4, 0, clearance: 1), Is.EqualTo(2f), "With space around");
                Assert.That(GetShift(boss, 0, 4), Is.EqualTo(1f), "Next to the shuttle");
                Assert.That(GetShift(boss, -4, 0), Is.EqualTo(1f), "Next to the rock");
                Assert.That(GetShift(boss, -4, 0, ignored: gatherable), Is.Zero, "In place of the rock");
                Assert.That(GetShift(boss, 12, 0), Is.EqualTo(5f), "Inside the arena");
            }
        });
    }

    /// <summary>
    /// На сколько тайлов найденное место отстоит от желаемого.
    /// </summary>
    private float GetShift(
        Entity<BossEncounterComponent> boss,
        int x,
        int y,
        int clearance = 0,
        EntityWhitelist? ignored = null)
    {
        var wanted = At(x, y);
        var found = _encounter.TryFindFreeTile(
            boss,
            _transform.ToMapCoordinates(wanted),
            out var place,
            clearance,
            ignored);

        Assert.That(found, Is.True);
        return (place.Position - wanted.Position).Length();
    }

    /// <summary>
    /// К кому ИИ ведёт босса и кого бьёт когтями.
    /// </summary>
    private EntityUid GetAiTarget(EntityUid boss)
    {
        var blackboard = SComp<HTNComponent>(boss).Blackboard;
        return blackboard.GetValueOrDefault<EntityUid>(NPCBlackboard.CurrentOrderedTarget, SEntMan);
    }

    private float GetHealth(EntityUid boss)
    {
        return _threshold.GetThresholdForState(boss, MobState.Dead).Float();
    }
}
