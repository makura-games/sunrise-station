#nullable enable
using System.Linq;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server._Sunrise.TileAttacks;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._Sunrise.TileAttacks;

/// <summary>
/// Куда идут преследователи и когда исчезают.
/// </summary>
[TestOf(typeof(TileAttackChaserSystem))]
public sealed class TileAttackChaserTest : ArenaFixture
{
    private const string Walker = "SunriseChaserTestWalker";
    private const string Pool = "SunriseChaserTestPool";

    [TestPrototypes]
    private const string Prototypes = @"
- type: tileAttack
  id: SunriseChaserTestStep
  shape: !type:TileAttackSquare
    radius: 0
  windup: 0.2
  damage:
    types:
      Heat: 10

- type: entity
  id: SunriseChaserTestWalker
  components:
  - type: TileAttackChaser
    attack: SunriseChaserTestStep
    stepDelay: 0.2
    stepsPerTurn: 2
    lifetime: 6

- type: entity
  id: SunriseChaserTestPool
  components:
  - type: TileAttackChaser
    attack: SunriseChaserTestStep
    stepDelay: 0.2
    targetSpread: 1
    lifetime: 1.9
";

    [SidedDependency(Side.Server)] private readonly MobStateSystem _mobState = default!;
    [SidedDependency(Side.Server)] private readonly TileAttackChaserSystem _chaser = default!;

    [Test]
    public async Task ReachesTheTargetWithoutTurningBack()
    {
        EntityUid target = default;
        await Server.WaitAssertion(() =>
        {
            target = SpawnMob(4, 0);
            Assert.That(_chaser.TryStart(SpawnMob(0, 0), At(0, 0), target, Walker), Is.True);
        });

        // Цель перебегает за спину преследователю, и ему приходится обходить
        var attacks = await RecordAttacks(0.5f);
        await Server.WaitPost(() => MoveTo(target, -5, 0));
        attacks.AddRange(await RecordAttacks(6));

        await Server.WaitAssertion(() =>
        {
            using (Assert.EnterMultipleScope())
            {
                Assert.That(GetDamage(target), Is.GreaterThan(0f), "The target only stood there");
                Assert.That(SEntMan.Count<TileAttackChaserComponent>(), Is.Zero, "The chaser outlived its time");
            }
        });

        var tiles = attacks.Select(attack => attack.Centre).ToList();
        Assert.That(tiles[0], Is.EqualTo(new Vector2i(1, 0)), "It starts next to its caster, towards the target");

        for (var i = 1; i < tiles.Count; i++)
        {
            Assert.That((tiles[i] - tiles[i - 1]).Length, Is.EqualTo(1f), $"Step {i} is not to a neighbouring tile");
            if (i > 1)
                Assert.That(tiles[i], Is.Not.EqualTo(tiles[i - 2]), $"Step {i} goes back");
        }
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task DisappearsWithoutItsCasterOrTarget(bool caster)
    {
        EntityUid boss = default, target = default;
        await Server.WaitAssertion(() =>
        {
            boss = SpawnMob(0, 0);
            target = SpawnMob(8, 0);
            Assert.That(_chaser.TryStart(boss, At(0, 0), target, Walker), Is.True);
        });

        await RunSeconds(0.5f);
        await Server.WaitPost(() => _mobState.ChangeMobState(caster ? boss : target, MobState.Dead));
        await RunSeconds(0.5f);

        await Server.WaitAssertion(() => Assert.That(SEntMan.Count<TileAttackChaserComponent>(), Is.Zero));
    }

    [Test]
    public async Task PoolsAppearOnlyNextToTheTarget()
    {
        await Server.WaitAssertion(() =>
        {
            Assert.That(_chaser.TryStart(SpawnMob(0, 0), At(0, 0), SpawnMob(6, 3), Pool), Is.True);
        });

        var attacks = await RecordAttacks(3);
        var tiles = attacks.Select(attack => attack.Centre).ToList();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(tiles, Has.Count.EqualTo(10), "One pool per step for the whole life");
            Assert.That(tiles.TrueForAll(tile => Math.Abs(tile.X - 6) <= 1 && Math.Abs(tile.Y - 3) <= 1), Is.True);
        }
    }

    [Test]
    public async Task SeveralChasersStartInDifferentDirections()
    {
        await Server.WaitAssertion(() =>
        {
            var boss = SpawnMob(0, 0);
            var target = SpawnMob(8, 0);
            for (var i = 0; i < 4; i++)
            {
                Assert.That(_chaser.TryStart(boss, At(0, 0), target, Walker, quarterTurns: i), Is.True);
            }
        });

        var attacks = await RecordAttacks(0.1f);
        var tiles = attacks.Select(attack => attack.Centre);
        Assert.That(tiles, Is.EquivalentTo(new Vector2i[] { new(1, 0), new(0, 1), new(-1, 0), new(0, -1) }));
    }
}
