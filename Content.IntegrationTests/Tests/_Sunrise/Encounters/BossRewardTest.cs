#nullable enable
using System.Linq;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.IntegrationTests.Tests._Sunrise.Helpers;
using Content.Server._Sunrise.Encounters;
using Content.Shared.Administration.Systems;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Robust.Shared.Audio.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._Sunrise.Encounters;

/// <summary>
/// Кому и сколько раз достаётся награда за босса и куда падает добыча.
/// </summary>
[TestOf(typeof(BossRewardSystem))]
public sealed class BossRewardTest : SurfaceFixture
{
    private const string Boss = "SunriseBossRewardTestBoss";
    private const string Trophy = "SunriseBossRewardTestTrophy";
    private const string Chest = "SunriseBossRewardTestChest";
    private const string Lava = "FloorLavaEntity";
    private const string Wall = "WallSolid";
    private const string VictorySound = "/Audio/Effects/hit_kick.ogg";

    private const int Tickets = 40;

    [TestPrototypes]
    private static readonly string Prototypes = $@"
- type: entity
  id: {Trophy}

- type: entity
  id: {Chest}

- type: entity
  id: {Boss}
  parent: SunriseBossTestBoss
  components:
  - type: BossReward
    tickets: {Tickets}
    loot:
      id: {Trophy}
    chest: {Chest}
    announcement: sunrise-encounters-ash-drake-defeated
    announcementSound:
      path: {VictorySound}
";

    [SidedDependency(Side.Server)] private readonly MobStateSystem _mobState = default!;
    [SidedDependency(Side.Server)] private readonly RejuvenateSystem _rejuvenate = default!;

    [Test]
    public async Task EveryParticipantIsPaidAndTheLootIsShared()
    {
        EntityUid[] players = [await AddPlayer(3, 0), await AddPlayer(0, 3), await AddPlayer(-3, 0)];
        var boss = await StartFight();

        await Server.WaitAssertion(() =>
        {
            Kill(boss, players[0]);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(players.Select(CountTickets), Is.All.EqualTo(Tickets));
                Assert.That(Find(Trophy), Has.Count.EqualTo(1));
                Assert.That(Find(Chest), Has.Count.EqualTo(2), "One chest for every two participants");
            }
        });
    }

    [Test]
    public async Task RevivedBossPaysNothing()
    {
        var player = await AddPlayer(3, 0);
        var boss = await StartFight();

        await Server.WaitAssertion(() =>
        {
            Kill(boss, player);
            _rejuvenate.PerformRejuvenate(boss);
        });

        await WaitForFight(boss);
        await Server.WaitAssertion(() =>
        {
            Kill(boss, player);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(CountTickets(player), Is.EqualTo(Tickets));
                Assert.That(Find(Trophy), Has.Count.EqualTo(1));
                Assert.That(Find(Chest), Has.Count.EqualTo(1));
            }
        });
    }

    [Test]
    public async Task DeletedBossLeavesNothing()
    {
        var player = await AddPlayer(3, 0);
        var boss = await StartFight();

        await Server.WaitAssertion(() =>
        {
            SDeleteNow(boss);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(CountTickets(player), Is.Zero);
                Assert.That(Find(Trophy), Is.Empty);
                Assert.That(Find(Chest), Is.Empty);
            }
        });
    }

    [Test]
    [RunOnSide(Side.Server)]
    public void BossThatDiedWithoutPlayersLeavesNothing()
    {
        _mobState.ChangeMobState(SSpawnAtPosition(Boss, At(0, 0)), MobState.Dead);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(Find(Trophy), Is.Empty);
            Assert.That(Find(Chest), Is.Empty);
        }
    }

    [Test]
    public async Task LootLandsOnTheNearestSafeTile()
    {
        var gap = new Vector2i(2, 0);
        var player = await AddPlayer(3, 0);

        await Server.WaitPost(() =>
        {
            // Под боссом озеро лавы, а вокруг него стены с единственным проходом
            for (var x = -2; x <= 2; x++)
            {
                for (var y = -2; y <= 2; y++)
                {
                    if (new Vector2i(x, y) != gap)
                        SSpawnAtPosition(Math.Max(Math.Abs(x), Math.Abs(y)) == 2 ? Wall : Lava, At(x, y));
                }
            }
        });

        var boss = await StartFight();
        await Server.WaitAssertion(() =>
        {
            Kill(boss, player);
            Assert.That(Find(Trophy).Concat(Find(Chest)).Select(GetTile), Is.EqualTo(new[] { gap, gap }));
        });
    }

    [Test]
    public async Task SecondVictoryOnTheMapIsNotAnnounced()
    {
        var player = await AddPlayer(3, 0);
        var first = await StartFight();
        var second = await StartFight();

        await Server.WaitAssertion(() =>
        {
            Kill(first, player);
            Kill(second, player);

            var announcements = SEntMan.AllEntities<AudioComponent>().Count(x => x.Comp.FileName == VictorySound);
            using (Assert.EnterMultipleScope())
            {
                Assert.That(announcements, Is.EqualTo(1));
                Assert.That(CountTickets(player), Is.EqualTo(Tickets * 2), "Both fights are paid");
            }
        });
    }

    /// <summary>
    /// Ставит босса в середину и ждёт, пока игроки рядом его не разбудят.
    /// </summary>
    private async Task<EntityUid> StartFight()
    {
        var boss = await SpawnAtPosition(Boss, At(0, 0));
        await WaitForFight(boss);
        return boss;
    }

    private Task WaitForFight(EntityUid boss)
    {
        return PoolManager.WaitUntil(
            Server,
            () => SComp<BossEncounterComponent>(boss).State == BossEncounterState.Fighting);
    }

    /// <summary>
    /// Убивает босса одним ударом, сколько бы здоровья ни прибавили ему участники.
    /// </summary>
    private void Kill(EntityUid boss, EntityUid player)
    {
        Damage(boss, LethalDamage * 3, player);
        Assert.That(_mobState.IsDead(boss), Is.True);
    }
}
