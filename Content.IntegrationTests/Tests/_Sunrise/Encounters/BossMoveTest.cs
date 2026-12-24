#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server._Sunrise.Encounters;
using Content.Server._Sunrise.TileAttacks;
using Content.Shared.ActionBlocker;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Robust.Shared.Physics.Components;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Sunrise.Encounters;

/// <summary>
/// Какие приёмы босс выбирает, в каком порядке выполняет и что от него остаётся, если приём оборвать.
/// </summary>
[TestOf(typeof(BossMoveSystem))]
public sealed class BossMoveTest : BossFixture
{
    private const string First = "SunriseBossTestFirst";
    private const string Second = "SunriseBossTestSecond";
    private const string Third = "SunriseBossTestThird";

    private const string Picky = "SunriseBossTestPicky";
    private const string Watcher = "SunriseBossTestWatcher";
    private const string Rhythmic = "SunriseBossTestRhythmic";
    private const string Angry = "SunriseBossTestAngry";
    private const string Unfair = "SunriseBossTestUnfair";
    private const string Lucky = "SunriseBossTestLucky";
    private const string Rooted = "SunriseBossTestRooted";
    private const string Shy = "SunriseBossTestShy";
    private const string Hunter = "SunriseBossTestHunter";
    private const string Blinker = "SunriseBossTestBlinker";
    private const string Flyer = "SunriseBossTestFlyer";
    private static readonly EntProtoId Wall = "WallSolid";

    [TestPrototypes]
    private const string Prototypes = @"
- type: tileAttack
  id: SunriseBossTestFirst
  shape: !type:TileAttackSquare
    radius: 0

- type: tileAttack
  id: SunriseBossTestSecond
  shape: !type:TileAttackSquare
    radius: 0

- type: tileAttack
  id: SunriseBossTestThird
  shape: !type:TileAttackSquare
    radius: 0

- type: entity
  id: SunriseBossTestPicky
  parent: SunriseBossTestBoss
  components:
  - type: BossMoves
    pause: 0.5
    moves:
    - move: !type:TileAttackMove
        attack: SunriseBossTestFirst
      maxHealth: 0.5
    - move: !type:TileAttackMove
        attack: SunriseBossTestSecond
      maxRange: 2
    - move: !type:TileAttackMove
        attack: SunriseBossTestThird

- type: entity
  id: SunriseBossTestWatcher
  parent: SunriseBossTestBoss
  components:
  - type: BossMoves
    pause: 0.3
    moves:
    - move: !type:TileAttackMove
        attack: SunriseBossTestFirst
      hiddenFor: 2
    - move: !type:TileAttackMove
        attack: SunriseBossTestSecond
      lineOfSight: true
    - move: !type:TileAttackMove
        attack: SunriseBossTestThird

- type: entity
  id: SunriseBossTestRhythmic
  parent: SunriseBossTestBoss
  components:
  - type: BossMoves
    pause: 1
    moves:
    - move: !type:TileAttackMove
        attack: SunriseBossTestFirst
      cooldown: 2.5
      pauseMultiplier: 2
    - move: !type:TileAttackMove
        attack: SunriseBossTestSecond

- type: entity
  id: SunriseBossTestAngry
  parent: SunriseBossTestBoss
  components:
  - type: BossMoves
    rageFullAt: 0.5
    pause: 2
    pausePerRage: -1.5
    moves:
    - move: !type:TileAttackMove
        attack: SunriseBossTestFirst

- type: entity
  id: SunriseBossTestUnfair
  parent: SunriseBossTestBoss
  components:
  - type: BossMoves
    pause: 0.5
    moves:
    - move: !type:TileAttackMove
        attack: SunriseBossTestFirst
      otherTargetChance: 1

- type: entity
  id: SunriseBossTestLucky
  parent: SunriseBossTestBoss
  components:
  - type: BossMoves
    pause: 0.2
    moves:
    - move: !type:RandomMove
        options:
        - move: !type:TileAttackMove
            attack: SunriseBossTestFirst
        - move: !type:TileAttackMove
            attack: SunriseBossTestSecond
        - move: !type:TileAttackMove
            attack: SunriseBossTestThird
          minRange: 5

- type: entity
  id: SunriseBossTestRooted
  parent: SunriseBossTestBoss
  components:
  - type: BossMoves
    pause: 60
    moves:
    - move: !type:SeriesMove
        count: 4
        interval: 0.5
        windup: 1
        root: true
        moves:
        - move: !type:TileAttackMove
            attack: SunriseBossTestFirst
        - move: !type:TileAttackMove
            attack: SunriseBossTestSecond
          maxHealth: 0.5
        - move: !type:TileAttackMove
            attack: SunriseBossTestThird

- type: entity
  id: SunriseBossTestShy
  parent: SunriseBossTestBoss
  components:
  - type: BossMoves
    pause: 60
    moves:
    - move: !type:SeriesMove
        count: 20
        interval: 0.3
        stopRange: 2
        moves:
        - move: !type:TileAttackMove
            attack: SunriseBossTestFirst

- type: entity
  id: SunriseBossTestChaser
  components:
  - type: TileAttackChaser
    attack: SunriseBossTestFirst

- type: entity
  id: SunriseBossTestHunter
  parent: SunriseBossTestBoss
  components:
  - type: BossMoves
    pause: 60
    moves:
    - move: !type:ChaserMove
        chaser: SunriseBossTestChaser
        count: 2

- type: entity
  id: SunriseBossTestBlinker
  parent: SunriseBossTestBoss
  components:
  - type: BossMoves
    pause: 60
    moves:
    - move: !type:BlinkMove
        attack: SunriseBossTestFirst

- type: tileAttack
  id: SunriseBossTestLanding
  shape: !type:TileAttackSquare
    radius: 1
  windup: 0.5
  damage:
    types:
      Heat: 10

- type: entity
  id: SunriseBossTestFlyer
  parent: SunriseBossTestBoss
  components:
  - type: BossMoves
    pause: 60
    moves:
    - move: !type:SwoopMove
        attack: SunriseBossTestLanding
        climbTime: 4
";

    [SidedDependency(Side.Server)] private readonly ActionBlockerSystem _blocker = default!;
    [SidedDependency(Side.Server)] private readonly BossMoveSystem _moves = default!;
    [SidedDependency(Side.Server)] private readonly MobStateSystem _mobState = default!;

    [TestCase(0, 3, Third)]
    [TestCase(0, 1, Second)]
    [TestCase(600, 1, First)]
    public async Task TakesTheFirstMoveThatFits(int damage, int distance, string expected)
    {
        var (boss, player) = await StartFight(Picky, await Server.AddDummySession());
        await Server.WaitPost(() =>
        {
            Hurt(boss, damage, player);
            MoveTo(player, distance, 0);
        });

        var attacks = await RecordAttacks(2);
        Assert.That(attacks, Has.Count.GreaterThan(1));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(attacks.Select(x => x.Attack), Is.All.EqualTo(expected));
            Assert.That(attacks.Select(x => x.Centre), Is.All.EqualTo(new Vector2i(distance, 0)));
        }
    }

    [Test]
    public async Task HidingFromTheBossChangesItsMoves()
    {
        await StartFight(Watcher, await Server.AddDummySession());
        var seen = await RecordAttacks(1);

        await Server.WaitPost(() => SSpawnAtPosition(Wall, At(1, 0)));
        var hidden = await RecordAttacks(4);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(seen.Select(x => x.Attack).Distinct(), Is.EqualTo(new[] { Second }));
            Assert.That(hidden.Select(x => x.Attack).Distinct(), Is.EqualTo(new[] { Third, First }));
        }
    }

    [Test]
    public async Task CooldownAndPauseMultiplierSetTheRhythm()
    {
        var (_, attacks) = await RecordFight(Rhythmic, 8);
        Assert.That(attacks, Has.Count.GreaterThan(3));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(attacks.Take(4).Select(x => x.Attack), Is.EqualTo(new[] { First, Second, First, Second }));
            Assert.That(GetGaps(attacks).Take(3), Is.EqualTo(new[] { 2.0, 1.0, 2.0 }).Within(0.1));
        }
    }

    // Ярость полная, когда потеряна половина здоровья
    [TestCase(0, 2.0)]
    [TestCase(250, 1.25)]
    [TestCase(600, 0.5)]
    public async Task RageShortensThePause(int damage, double pause)
    {
        var (boss, player) = await StartFight(Angry, await Server.AddDummySession());
        await Server.WaitPost(() => Hurt(boss, damage, player));

        var attacks = await RecordAttacks(7);
        Assert.That(attacks, Has.Count.GreaterThan(2));
        Assert.That(GetGaps(attacks)[^1], Is.EqualTo(pause).Within(0.1));
    }

    [Test]
    public async Task MayAttackSomeoneElse()
    {
        var sessions = await Server.AddDummySessions(2);
        await Server.WaitAssertion(() => SpawnPlayer(sessions[1], At(0, 6)));
        var (boss, first) = await StartFight(Unfair, sessions[0]);
        var attacks = await RecordAttacks(3);

        await Server.WaitAssertion(() =>
        {
            var other = SComp<BossEncounterComponent>(boss).Target == first ? new Vector2i(0, 6) : new Vector2i(3, 0);
            Assert.That(attacks, Has.Count.GreaterThan(1));
            Assert.That(attacks.Select(x => x.Centre), Is.All.EqualTo(other));
        });
    }

    [Test]
    public async Task BossControlledByPlayerDoesNotAttackOnItsOwn()
    {
        var sessions = await Server.AddDummySessions(2);
        var (boss, _) = await StartFight(Lucky, sessions[0]);
        await Server.WaitAssertion(() => Assert.That(Server.PlayerMan.SetAttachedEntity(sessions[1], boss), Is.True));

        Assert.That(await RecordAttacks(2), Is.Empty);
    }

    [Test]
    public async Task RandomMoveChoosesOnlyFromWhatFits()
    {
        await StartFight(Lucky, await Server.AddDummySession());
        var attacks = await RecordAttacks(10);

        Assert.That(attacks.Select(x => x.Attack).Distinct(), Is.EquivalentTo(new[] { First, Second }));
    }

    [Test]
    public async Task SeriesRootsTheBossAndSkipsWhatDoesNotFit()
    {
        var (boss, _) = await StartFight(Rooted, await Server.AddDummySession());
        await RunSeconds(0.5f);
        await Server.WaitAssertion(() =>
        {
            using (Assert.EnterMultipleScope())
            {
                Assert.That(_blocker.CanMove(boss), Is.False, "It walks during the windup");
                Assert.That(IsAiEnabled(boss), Is.True, "It may still bite those who came close");
            }
        });

        var attacks = await RecordAttacks(3);
        await Server.WaitAssertion(() =>
        {
            using (Assert.EnterMultipleScope())
            {
                Assert.That(attacks.Select(x => x.Attack), Is.EqualTo(new[] { First, Third, First }));
                Assert.That(GetGaps(attacks), Is.EqualTo(new[] { 0.5, 0.5 }).Within(0.1));
                Assert.That(_blocker.CanMove(boss), Is.True, "The series is over");
            }
        });
    }

    [Test]
    public async Task SeriesStopsNextToTheTarget()
    {
        var (_, player) = await StartFight(Shy, await Server.AddDummySession());
        var far = await RecordAttacks(1);

        await Server.WaitPost(() => MoveTo(player, 1, 0));
        var close = await RecordAttacks(2);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(far, Has.Count.GreaterThan(1));
            Assert.That(close, Is.Empty);
        }
    }

    [Test]
    public async Task ChasersAreSharedBetweenTheTargets()
    {
        var sessions = await Server.AddDummySessions(2);
        EntityUid second = default;
        await Server.WaitAssertion(() => second = SpawnPlayer(sessions[1], At(0, 6)));
        var (_, first) = await StartFight(Hunter, sessions[0]);
        await RunSeconds(0.2f);

        await Server.WaitAssertion(() =>
        {
            var targets = SEntMan.AllEntities<TileAttackChaserComponent>().Select(x => x.Comp.Target);
            Assert.That(targets, Is.EquivalentTo(new[] { first, second }));
        });
    }

    [Test]
    public async Task BlinkMovesToTheTargetAndAttacksBothEnds()
    {
        var (boss, attacks) = await RecordFight(Blinker, 5);
        await Server.WaitAssertion(() =>
        {
            using (Assert.EnterMultipleScope())
            {
                Assert.That(attacks.Select(x => x.Centre), Is.EquivalentTo(new Vector2i[] { new(0, 0), new(3, 0) }));
                Assert.That(GetTile(boss), Is.EqualTo(new Vector2i(3, 0)));
                AssertGrounded(boss, true);
            }
        });
    }

    [Test]
    public async Task SwoopLandsOnTheTarget()
    {
        var (boss, player) = await StartFlight();
        await Server.WaitPost(() => MoveTo(player, -5, 3));
        await PoolManager.WaitUntil(Server, () => !_moves.IsPhased(boss));

        // Удар посадки и сама посадка могут разойтись на тик
        await RunSeconds(0.3f);
        await Server.WaitAssertion(() =>
        {
            using (Assert.EnterMultipleScope())
            {
                Assert.That(GetTile(boss), Is.EqualTo(new Vector2i(-5, 3)));
                Assert.That(GetDamage(player), Is.EqualTo(10f));
                Assert.That(IsAiEnabled(boss), Is.False, "It does not catch its breath");
            }
        });

        await RunSeconds(1);
        await Server.WaitAssertion(() => AssertGrounded(boss, true));
    }

    [Test]
    public async Task PlayersLeavingDuringTheFlightLandTheBossAtHome()
    {
        var (boss, player) = await StartFlight();
        await Server.WaitPost(() => MoveTo(player, 12, 12));
        await WaitForState(boss, BossEncounterState.Returning);

        await Server.WaitAssertion(() =>
        {
            Assert.That(GetTile(boss), Is.EqualTo(Vector2i.Zero));
            MoveTo(player, 3, 0);
            AssertGrounded(boss, false);
        });
    }

    [Test]
    public async Task LosingTheMovesDuringTheFlightLandsTheBoss()
    {
        var (boss, _) = await StartFlight();
        await Server.WaitAssertion(() =>
        {
            SEntMan.RemoveComponent<BossMovesComponent>(boss);
            AssertGrounded(boss, true);
        });

        await RunSeconds(1);
        await Server.WaitAssertion(() => Assert.That(GetState(boss), Is.EqualTo(BossEncounterState.Fighting)));
    }

    [Test]
    public async Task DeathDuringTheFlightLeavesAnOrdinaryBody()
    {
        var (boss, _) = await StartFlight();
        await Server.WaitAssertion(() =>
        {
            _mobState.ChangeMobState(boss, MobState.Dead);
            Hurt(boss, 100);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(SComp<PhysicsComponent>(boss).CanCollide, Is.True);
                Assert.That(GetDamage(boss), Is.EqualTo(100f));
                Assert.That(IsAiEnabled(boss), Is.False);
            }
        });
    }

    [Test]
    public async Task DeletionDuringTheFlightCancelsTheLanding()
    {
        var (boss, _) = await StartFlight();
        await Server.WaitPost(() => SDeleteNow(boss));
        Assert.That(await RecordAttacks(6), Is.Empty);
    }

    /// <summary>
    /// Начинает бой и ждёт, пока босс не поднимется в воздух. Набирать высоту он будет ещё четыре секунды.
    /// </summary>
    private async Task<(EntityUid Boss, EntityUid Player)> StartFlight()
    {
        var (boss, player) = await StartFight(Flyer, await Server.AddDummySession());
        await PoolManager.WaitUntil(Server, () => _moves.IsPhased(boss));

        await Server.WaitAssertion(() =>
        {
            Hurt(boss, 100, player);
            using (Assert.EnterMultipleScope())
            {
                Assert.That(SComp<PhysicsComponent>(boss).CanCollide, Is.False);
                Assert.That(_blocker.CanMove(boss), Is.False);
                Assert.That(IsAiEnabled(boss), Is.False);
                Assert.That(GetDamage(boss), Is.Zero);
            }
        });

        return (boss, player);
    }

    /// <summary>
    /// Проверяет, что босс снова подвижен, уязвим и сталкивается с остальными.
    /// </summary>
    private void AssertGrounded(EntityUid boss, bool aiEnabled)
    {
        Hurt(boss, 100);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(SComp<PhysicsComponent>(boss).CanCollide, Is.True, "Collision");
            Assert.That(_blocker.CanMove(boss), Is.True, "Movement");
            Assert.That(GetDamage(boss), Is.EqualTo(100f), "Damage");
            Assert.That(IsAiEnabled(boss), Is.EqualTo(aiEnabled), "AI");
        }
    }

    /// <summary>
    /// Записывает атаки с самого пробуждения босса, которое занимает меньше двух секунд.
    /// </summary>
    private async Task<(EntityUid Boss, List<RecordedAttack> Attacks)> RecordFight(EntProtoId prototype, float seconds)
    {
        var session = await Server.AddDummySession();
        EntityUid boss = default;
        await Server.WaitAssertion(() =>
        {
            boss = SpawnBoss(prototype);
            SpawnPlayer(session, At(3, 0));
        });

        return (boss, await RecordAttacks(seconds));
    }

    /// <summary>
    /// Сколько секунд прошло между началами соседних атак.
    /// </summary>
    private static List<double> GetGaps(List<RecordedAttack> attacks)
    {
        return attacks.Zip(attacks.Skip(1), (previous, next) => (next.Time - previous.Time).TotalSeconds).ToList();
    }
}
