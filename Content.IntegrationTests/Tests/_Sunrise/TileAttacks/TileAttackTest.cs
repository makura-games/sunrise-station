#nullable enable
using System.Collections.Generic;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server._Sunrise.TileAttacks;
using Content.Shared._Sunrise.TileAttacks;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Stunnable;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;
using Robust.Shared.Spawners;

namespace Content.IntegrationTests.Tests._Sunrise.TileAttacks;

/// <summary>
/// Кого, когда и какими тайлами бьёт атака.
/// </summary>
[TestOf(typeof(TileAttackSystem))]
public sealed class TileAttackTest : ArenaFixture
{
    private const string Blast = "SunriseTileAttackTestBlast";
    private const string Cross = "SunriseTileAttackTestCross";
    private const string Rings = "SunriseTileAttackTestRings";
    private const string Aimed = "SunriseTileAttackTestAimed";
    private const string Scatter = "SunriseTileAttackTestScatter";
    private const string Mining = "SunriseTileAttackTestMining";
    private const string Landing = "SunriseTileAttackTestLanding";

    private static readonly EntProtoId Wall = "WallSolid";
    private static readonly EntProtoId Rock = "AsteroidRock";
    private static readonly EntProtoId Mech = "MechRipley";

    [TestPrototypes]
    private const string Prototypes = @"
- type: tileAttack
  id: SunriseTileAttackTestBlast
  shape: !type:TileAttackSquare
    radius: 1
  windup: 1
  impactWindow: 0.3
  damage:
    types:
      Heat: 10

- type: tileAttack
  id: SunriseTileAttackTestCross
  shape: !type:TileAttackLines
    length: 3
    angles: [ 0, 90, 180, 270 ]
  windup: 0.5
  damage:
    types:
      Heat: 10

- type: tileAttack
  id: SunriseTileAttackTestLineStopped
  shape: !type:TileAttackLines
    length: 5
    angles: [ 0 ]
    stopAtWalls: true
  windup: 0.5
  damage:
    types:
      Heat: 10

- type: tileAttack
  id: SunriseTileAttackTestLinePiercing
  shape: !type:TileAttackLines
    length: 5
    angles: [ 0 ]
  windup: 0.5
  damage:
    types:
      Heat: 10

- type: tileAttack
  id: SunriseTileAttackTestAimed
  shape: !type:TileAttackLines
    length: 3
    angles: [ 0 ]
    relativeToTarget: true
    snapAngle: 45

- type: tileAttack
  id: SunriseTileAttackTestRings
  shape: !type:TileAttackSquare
    radius: 3
    expand: true
  windup: 0.5
  stepDelay: 0.2
  stepDelayRemaining: 0.1
  damage:
    types:
      Heat: 10

- type: tileAttack
  id: SunriseTileAttackTestRingsEachStep
  shape: !type:TileAttackSquare
    radius: 3
    expand: true
  windup: 0.5
  stepDelay: 0.2
  stepDelayRemaining: 0.1
  oncePerAttack: false
  damage:
    types:
      Heat: 10

- type: tileAttack
  id: SunriseTileAttackTestScatter
  shape: !type:TileAttackScatter
    radius: 3
    chance: 0.1
    tilesPerExtraTarget: 4
    maxTiles: 10

- type: tileAttack
  id: SunriseTileAttackTestMining
  shape: !type:TileAttackSquare
    radius: 1
  windup: 0.2
  destroys:
    components: [ Gatherable ]

- type: tileAttack
  id: SunriseTileAttackTestLanding
  shape: !type:TileAttackSquare
    radius: 1
  windup: 0.2
  damage:
    types:
      Blunt: 50
  knockdown: 2
  throwDistance: 3
";

    [SidedDependency(Side.Server)] private readonly MobStateSystem _mobState = default!;
    [SidedDependency(Side.Server)] private readonly TileAttackSystem _tileAttack = default!;

    [Test]
    public async Task HitsOnceOnlyThoseWhoStayed()
    {
        EntityUid caster = default, stayed = default, left = default;
        await Server.WaitAssertion(() =>
        {
            caster = SpawnMob(0, 0);
            stayed = SpawnMob(1, 1);
            left = SpawnMob(-1, 0);
            Assert.That(_tileAttack.TryStart(caster, At(0, 0), null, Blast), Is.True);
        });

        await RunSeconds(0.9f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(GetDamage(stayed), Is.Zero, "The warning already hurts");
            MoveTo(left, -3, 0);
        });

        await RunSeconds(1);
        await Server.WaitAssertion(() =>
        {
            using (Assert.EnterMultipleScope())
            {
                Assert.That(GetDamage(stayed), Is.EqualTo(10f), "Who stayed");
                Assert.That(GetDamage(left), Is.Zero, "Who left");
                Assert.That(GetDamage(caster), Is.Zero, "The caster");
                Assert.That(SEntMan.Count<ActiveTileAttackComponent>(), Is.Zero, "The attack never ends");
            }
        });
    }

    [TestCase(1.1f, true)]
    [TestCase(1.5f, false)]
    public async Task HitsWhoeverStepsInUntilTheImpactEnds(float arrival, bool hit)
    {
        EntityUid victim = default;
        await Server.WaitAssertion(() =>
        {
            victim = SpawnMob(3, 0);
            Assert.That(_tileAttack.TryStart(SpawnMob(0, -5), At(0, 0), null, Blast), Is.True);
        });

        await RunSeconds(arrival);
        await Server.WaitPost(() => MoveTo(victim, 1, 0));
        await RunSeconds(0.5f);

        await Server.WaitAssertion(() => Assert.That(GetDamage(victim), Is.EqualTo(hit ? 10f : 0f)));
    }

    [TestCase(1.9f, true)]
    [TestCase(2.1f, false)]
    public async Task CentreOfTheBodyDecides(float x, bool hit)
    {
        EntityUid victim = default;
        await Server.WaitAssertion(() =>
        {
            // Тело шире этого зазора и в обоих случаях задевает оба тайла
            victim = SSpawnAtPosition(Mob, new EntityCoordinates(Ground, x, 0.5f));
            Assert.That(_tileAttack.TryStart(SpawnMob(0, -5), At(0, 0), null, Blast), Is.True);
        });

        await RunSeconds(1.5f);
        await Server.WaitAssertion(() => Assert.That(GetDamage(victim), Is.EqualTo(hit ? 10f : 0f)));
    }

    [TestCase(3, 0, true)]
    [TestCase(2, 2, false)]
    public async Task LandedShuttleIsNoShelter(int x, int y, bool hit)
    {
        EntityUid victim = default;
        await Server.WaitAssertion(() =>
        {
            LandShuttle(x, y, Angle.FromDegrees(45));
            victim = SSpawnAtPosition(Mob, new EntityCoordinates(Shuttle, 0.5f, 0.5f));
            Assert.That(SEntMan.GetComponent<TransformComponent>(victim).GridUid, Is.EqualTo(Shuttle.Owner));
            Assert.That(_tileAttack.TryStart(SpawnMob(0, -5), At(0, 0), null, Cross), Is.True);
        });

        await RunSeconds(1);
        await Server.WaitAssertion(() => Assert.That(GetDamage(victim), Is.EqualTo(hit ? 10f : 0f)));
    }

    [TestCase("SunriseTileAttackTestLineStopped", 0f)]
    [TestCase("SunriseTileAttackTestLinePiercing", 10f)]
    public async Task WallStopsTheLine(string attack, float damageBehindTheWall)
    {
        EntityUid before = default, behind = default;
        await Server.WaitAssertion(() =>
        {
            before = SpawnMob(2, 0);
            behind = SpawnMob(4, 0);
            SSpawnAtPosition(Wall, At(3, 0));
            Assert.That(_tileAttack.TryStart(SpawnMob(0, 0), At(0, 0), null, attack), Is.True);
        });

        await RunSeconds(1);
        await Server.WaitAssertion(() =>
        {
            using (Assert.EnterMultipleScope())
            {
                Assert.That(GetDamage(before), Is.EqualTo(10f), "Before the wall");
                Assert.That(GetDamage(behind), Is.EqualTo(damageBehindTheWall), "Behind the wall");
            }
        });
    }

    [Test]
    public async Task RingsSpeedUpTowardsTheEdge()
    {
        // Замах 0.5, а между кольцами 0.2 и ещё по 0.1 за каждое следующее кольцо
        double[] expected = [0.5, 0.9, 1.2, 1.4];
        var victims = new EntityUid[expected.Length];
        var hits = new double[expected.Length];
        TimeSpan start = default;

        await Server.WaitAssertion(() =>
        {
            for (var i = 0; i < victims.Length; i++)
            {
                victims[i] = SpawnMob(i, 0);
            }

            start = SGameTiming.CurTime;
            Assert.That(_tileAttack.TryStart(SpawnMob(0, -5), At(0, 0), null, Rings), Is.True);
        });

        for (var tick = Pair.SecondsToTicks(2); tick > 0; tick--)
        {
            await RunTicksSync(1);
            await Server.WaitPost(() =>
            {
                for (var i = 0; i < victims.Length; i++)
                {
                    if (hits[i] == 0 && GetDamage(victims[i]) > 0f)
                        hits[i] = (SGameTiming.CurTime - start).TotalSeconds;
                }
            });
        }

        Assert.That(hits, Is.EqualTo(expected).Within(0.08));
    }

    [TestCase("SunriseTileAttackTestRings", 10f)]
    [TestCase("SunriseTileAttackTestRingsEachStep", 20f)]
    public async Task RunningAlongWithTheWaveHurtsOncePerAttackOrStep(string attack, float damage)
    {
        EntityUid victim = default;
        await Server.WaitAssertion(() =>
        {
            victim = SpawnMob(0, 0);
            Assert.That(_tileAttack.TryStart(SpawnMob(0, -5), At(0, 0), null, attack), Is.True);
        });

        // Центр бьёт в 0.5, второе кольцо в 1.2
        await RunSeconds(0.7f);
        await Server.WaitPost(() => MoveTo(victim, 2, 0));
        await RunSeconds(1);

        await Server.WaitAssertion(() => Assert.That(GetDamage(victim), Is.EqualTo(damage)));
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task LosingTheCasterCancelsOnlyWhatIsNotShownYet(bool deleted)
    {
        EntityUid caster = default, shown = default, next = default;
        await Server.WaitAssertion(() =>
        {
            caster = SpawnMob(0, -5);
            shown = SpawnMob(0, 0);
            next = SpawnMob(1, 0);
            Assert.That(_tileAttack.TryStart(caster, At(0, 0), null, Rings), Is.True);
        });

        // Центр уже предупреждает, а первое кольцо появится только через 0.4
        await RunSeconds(0.2f);
        await Server.WaitPost(() =>
        {
            if (deleted)
                SDeleteNow(caster);
            else
                _mobState.ChangeMobState(caster, MobState.Dead);
        });

        await RunSeconds(2);
        await Server.WaitAssertion(() =>
        {
            using (Assert.EnterMultipleScope())
            {
                Assert.That(GetDamage(shown), Is.EqualTo(10f), "The shown warning");
                Assert.That(GetDamage(next), Is.Zero, "The ring that had not started");
                Assert.That(SEntMan.Count<ActiveTileAttackComponent>(), Is.Zero);
            }
        });
    }

    [Test]
    public async Task AttackDisappearsWithItsGrid()
    {
        await Server.WaitAssertion(() =>
        {
            LandShuttle(0, 0);
            var origin = new EntityCoordinates(Shuttle, 0.5f, 0.5f);
            Assert.That(_tileAttack.TryStart(SpawnMob(5, 0), origin, null, Blast), Is.True);
        });

        await RunSeconds(0.5f);
        await Server.WaitPost(() => SDeleteNow(Shuttle));
        await RunSeconds(0.2f);

        await Server.WaitAssertion(() => Assert.That(SEntMan.Count<ActiveTileAttackComponent>(), Is.Zero));
    }

    [Test]
    public async Task SparesTheFallen()
    {
        EntityUid healthy = default, critical = default, dead = default;
        await Server.WaitAssertion(() =>
        {
            healthy = SpawnMob(-1, 0);
            critical = SpawnMob(0, 0);
            dead = SpawnMob(1, 0);

            Hurt(critical, 120);
            Hurt(dead, 200);
            Assert.That(_mobState.IsCritical(critical), Is.True);
            Assert.That(_mobState.IsDead(dead), Is.True);

            Assert.That(_tileAttack.TryStart(SpawnMob(0, -5), At(0, 0), null, Blast), Is.True);
        });

        await RunSeconds(1.5f);
        await Server.WaitAssertion(() =>
        {
            using (Assert.EnterMultipleScope())
            {
                Assert.That(GetDamage(healthy), Is.EqualTo(10f), "Healthy");
                Assert.That(GetDamage(critical), Is.EqualTo(122.5f), "Critical takes a quarter");
                Assert.That(GetDamage(dead), Is.EqualTo(200f), "Dead");
            }
        });
    }

    [TestCase(4, 1, 1, 0)]
    [TestCase(3, 4, 1, 1)]
    [TestCase(-1, -4, 0, -1)]
    public async Task LineSnapsToTheTarget(int targetX, int targetY, int stepX, int stepY)
    {
        await Server.WaitAssertion(() =>
        {
            var target = SpawnMob(targetX, targetY);
            Assert.That(_tileAttack.TryStart(SpawnMob(0, 0), At(0, 0), target, Aimed), Is.True);

            var step = new Vector2i(stepX, stepY);
            Assert.That(GetTiles(), Is.EquivalentTo(new[] { Vector2i.Zero, step, step * 2, step * 3 }));
        });
    }

    // В квадрате 49 тайлов, десятая часть - пять
    [TestCase(0, 5)]
    [TestCase(1, 9)]
    [TestCase(5, 10)]
    public async Task ScatterGrowsWithTheGroupUpToTheLimit(int extraTargets, int count)
    {
        await Server.WaitAssertion(() =>
        {
            var caster = SpawnMob(0, 0);
            Assert.That(_tileAttack.TryStart(caster, At(2, 2), null, Scatter, extraTargets: extraTargets), Is.True);

            var tiles = GetTiles();
            Assert.That(tiles, Has.Count.EqualTo(count));
            Assert.That(tiles.TrueForAll(tile => Math.Abs(tile.X - 2) <= 3 && Math.Abs(tile.Y - 2) <= 3), Is.True);
        });
    }

    [Test]
    public async Task DestroysOnlyWhatItMay()
    {
        EntityUid rock = default, wall = default;
        await Server.WaitAssertion(() =>
        {
            rock = SSpawnAtPosition(Rock, At(1, 0));
            wall = SSpawnAtPosition(Wall, At(-1, 0));
            Assert.That(_tileAttack.TryStart(SpawnMob(0, -5), At(0, 0), null, Mining), Is.True);
        });

        await RunSeconds(0.5f);
        await Server.WaitAssertion(() =>
        {
            using (Assert.EnterMultipleScope())
            {
                Assert.That(SEntMan.Deleted(rock), Is.True, "Rock");
                Assert.That(SEntMan.Deleted(wall), Is.False, "Wall");
            }
        });
    }

    [Test]
    public async Task LandingThrowsAwayAndKnocksDown()
    {
        EntityUid victim = default;
        await Server.WaitAssertion(() =>
        {
            victim = SpawnMob(1, 0);
            Assert.That(_tileAttack.TryStart(SpawnMob(0, -5), At(0, 0), null, Landing), Is.True);
        });

        await RunSeconds(1);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.HasComponent<KnockedDownComponent>(victim), Is.True);
            Assert.That(GetTile(victim).X, Is.GreaterThanOrEqualTo(3), "Thrown away from the centre");
        });
    }

    [Test]
    public async Task LandingHurtsTheMechButLeavesItInPlace()
    {
        EntityUid mech = default;
        await Server.WaitAssertion(() =>
        {
            mech = SSpawnAtPosition(Mech, At(1, 0));
            Assert.That(_tileAttack.TryStart(SpawnMob(0, -5), At(0, 0), null, Landing), Is.True);
        });

        await RunSeconds(1);
        await Server.WaitAssertion(() =>
        {
            using (Assert.EnterMultipleScope())
            {
                Assert.That(GetDamage(mech), Is.GreaterThan(0f));
                Assert.That(GetTile(mech), Is.EqualTo(new Vector2i(1, 0)));
            }
        });
    }

    [Test]
    public async Task ActionAttacksInTheChosenDirection()
    {
        await Server.WaitAssertion(() =>
        {
            var action = new TileAttackActionEvent
            {
                Performer = SpawnMob(2, 0),
                Target = At(2, 4),
                Attack = Aimed,
                AtTarget = false,
            };

            SEntMan.EventBus.RaiseEvent(EventSource.Local, action);
            Assert.That(action.Handled, Is.True, "The cooldown would not start");
            Assert.That(GetTiles(), Is.EquivalentTo(new Vector2i[] { new(2, 0), new(2, 1), new(2, 2), new(2, 3) }));

            // Уже обработанное событие второй атаки не даёт
            SEntMan.EventBus.RaiseEvent(EventSource.Local, action);
            Assert.That(SEntMan.Count<ActiveTileAttackComponent>(), Is.EqualTo(1));
        });
    }

    /// <summary>
    /// Проверяет все атаки игры: слишком большая нагружает сервер, а неисчезающие эффекты копятся до конца раунда.
    /// </summary>
    [Test]
    public async Task EveryAttackKeepsWithinTheBudget()
    {
        const int maxTiles = 170;

        await Server.WaitAssertion(() =>
        {
            var caster = SpawnMob(0, 0);
            var target = SpawnMob(5, 0);

            using (Assert.EnterMultipleScope())
            {
                foreach (var attack in SProtoMan.EnumeratePrototypes<TileAttackPrototype>())
                {
                    Assert.That(_tileAttack.TryStart(caster, At(0, 0), target, attack, 1f, 5), Is.True, attack.ID);
                    Assert.That(GetTiles(), Has.Count.LessThanOrEqualTo(maxTiles), attack.ID);
                    DeleteAttacks();

                    foreach (var effect in new[] { attack.CentreEffect, attack.TileEffect, attack.ImpactEffect })
                    {
                        if (effect is not { } id)
                            continue;

                        var disappears = SProtoMan.Index(id).HasComp<TimedDespawnComponent>(SEntMan.ComponentFactory);
                        Assert.That(disappears, Is.True, $"{attack.ID}: {id}");
                    }
                }
            }
        });
    }

    /// <summary>
    /// Тайлы единственной идущей атаки.
    /// </summary>
    private List<Vector2i> GetTiles()
    {
        var tiles = new List<Vector2i>();
        var query = SEntMan.EntityQueryEnumerator<ActiveTileAttackComponent>();
        while (query.MoveNext(out var attack))
        {
            tiles.AddRange(attack.TileSteps.Keys);
        }

        return tiles;
    }

    private void DeleteAttacks()
    {
        foreach (var attack in SEntMan.AllEntities<ActiveTileAttackComponent>())
        {
            SDeleteNow(attack);
        }
    }
}
