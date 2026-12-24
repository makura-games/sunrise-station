#nullable enable
using System.Linq;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server._Sunrise.Encounters;
using Content.Shared.Atmos.Components;
using Content.Shared.NPC;
using Content.Shared.Stacks;
using Content.Shared.Vehicle.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Sunrise.Encounters;

/// <summary>
/// Боссы Лаваленда от пробуждения до добычи.
/// </summary>
public sealed class LavalandBossesTest : BossFixture
{
    private const string Pandora = "SunriseLavalandBossesTestPandora";
    private const string Hierophant = "SunriseLavalandBossesTestHierophant";
    private const string Drake = "SunriseLavalandBossesTestDrake";
    private const string Chest = "SunriseNecropolisChest";
    private const string BurningGround = "SunriseBurningGround";
    private const string Human = "MobHuman";

    private static readonly ProtoId<StackPrototype> Tickets = "SalvageTicket";

    // Больше здоровья любого из боссов
    private const float LethalDamage = 20000f;

    // Любой босс успеет за это время проснуться и применить десяток приёмов
    private const int AttackTicks = 1200;

    [TestPrototypes]
    private const string Prototypes = $@"
- type: entity
  id: {Pandora}
  parent: SunriseMobPandora
  components:
  - type: BossEncounter
    resetDelay: 1
    fullResetDelay: 2

- type: entity
  id: {Hierophant}
  parent: SunriseMobHierophant
  components:
  - type: BossEncounter
    resetDelay: 1
    fullResetDelay: 2

- type: entity
  id: {Drake}
  parent: SunriseMobAshDrake
  components:
  - type: BossEncounter
    resetDelay: 1
    fullResetDelay: 2
";

    [SidedDependency(Side.Server)] private readonly BossMoveSystem _moves = default!;
    [SidedDependency(Side.Server)] private readonly VehicleSystem _vehicle = default!;

    [Test]
    public async Task PandoraFight()
    {
        await FightToTheEnd(Pandora);
        await Server.WaitAssertion(() => AssertReward(150, (Chest, 1)));
    }

    [Test]
    public async Task HierophantFight()
    {
        await FightToTheEnd(Hierophant);
        await Server.WaitAssertion(() => AssertReward(500, ("SunriseHierophantStaff", 1)));
    }

    [Test]
    public async Task DrakeFight()
    {
        await FightToTheEnd(Drake);
        await Server.WaitAssertion(() =>
            AssertReward(500, (Chest, 1), ("SunriseLavaStaff", 1), ("SunriseDrakeHide", 6)));
    }

    // Без приёмов остаётся только то, что босс делает силами ИИ
    [TestCase(Pandora, false)]
    [TestCase(Hierophant, false)]
    [TestCase(Drake, true)]
    public async Task FollowsThePlayer(string prototype, bool bites)
    {
        var session = await Server.AddDummySession();
        EntityUid boss = default, player = default;
        await Server.WaitAssertion(() =>
        {
            boss = SpawnBoss(prototype);
            SEntMan.RemoveComponent<BossMovesComponent>(boss);
            player = SpawnPlayer(session, At(5, 0));
        });

        await PoolManager.WaitUntil(Server, () => GetDistance(boss, player) < 2f);
        await RunSeconds(3);
        await Server.WaitAssertion(() => Assert.That(GetDamage(player) > 0f, Is.EqualTo(bites)));
    }

    [Test]
    public async Task DrakeBitesTheVehicleOfALoneDriver()
    {
        var session = await Server.AddDummySession();
        EntityUid boss = default, vehicle = default;
        await Server.WaitAssertion(() =>
        {
            boss = SpawnBoss(Drake);
            SEntMan.RemoveComponent<BossMovesComponent>(boss);
            vehicle = SSpawnAtPosition(Vehicle, At(5, 0));
            Assert.That(_vehicle.TryEnter(vehicle, SpawnPlayer(session, At(5, 0))), Is.True);
        });

        await PoolManager.WaitUntil(Server, () => GetDistance(boss, vehicle) < 2f);

        // За это время игра точно проверит, не пора ли усыпить моба, рядом с которым никого нет
        await RunSeconds(6);
        await Server.WaitAssertion(() =>
        {
            using (Assert.EnterMultipleScope())
            {
                Assert.That(GetDamage(vehicle), Is.GreaterThan(0f));
                Assert.That(
                    SEntMan.HasComponent<ActiveNPCComponent>(boss),
                    Is.True,
                    "The drake fell asleep next to a driver");
            }
        });
    }

    [Test]
    public async Task BurningGroundIgnitesAndGoesOut()
    {
        EntityUid ground = default, victim = default;
        await Server.WaitPost(() =>
        {
            ground = SSpawnAtPosition(BurningGround, At(0, 0));
            victim = SSpawnAtPosition(Human, At(0, 0));
        });

        await PoolManager.WaitUntil(Server, () => SComp<FlammableComponent>(victim).OnFire, maxTicks: 60);
        await RunSeconds(6);
        await Server.WaitAssertion(() => Assert.That(SEntMan.Deleted(ground), Is.True));
    }

    /// <summary>
    /// Весь бой: сон, первый удар босса, поражение игрока и его победа со второй попытки.
    /// </summary>
    private async Task FightToTheEnd(EntProtoId prototype)
    {
        var session = await Server.AddDummySession();
        EntityUid boss = default, player = default;
        await Server.WaitAssertion(() =>
        {
            LandShuttle(6, 0);
            boss = SpawnBoss(prototype);
            player = SpawnPlayer(session, At(12, 12));
        });

        await RunSeconds(2);
        await Server.WaitAssertion(() =>
        {
            Assert.That(GetState(boss), Is.EqualTo(BossEncounterState.Dormant), "Nobody is close");
            MoveTo(player, 4, 0);
        });

        await PoolManager.WaitUntil(Server, () => GetDamage(player) > 0f, AttackTicks);
        await Server.WaitAssertion(() =>
        {
            // Посреди телепортации или полёта босс неуязвим
            _moves.Stop(boss);
            Hurt(boss, 100, player);
            Assert.That(GetDamage(boss), Is.EqualTo(100f));

            // Игрок погибает и прилетает на шаттле в новом теле, но из шаттла пока не выходит
            var body = player;
            player = SpawnPlayer(session, new EntityCoordinates(Shuttle, 0.5f, 0.5f));
            SDeleteNow(body);
        });

        await WaitForState(boss, BossEncounterState.Dormant);
        await RunSeconds(1);
        await Server.WaitAssertion(() =>
        {
            using (Assert.EnterMultipleScope())
            {
                Assert.That(GetState(boss), Is.EqualTo(BossEncounterState.Dormant), "Woken up from another grid");
                Assert.That(GetDamage(boss), Is.Zero);
                Assert.That(GetTile(boss), Is.EqualTo(Vector2i.Zero), "Home");
            }

            MoveTo(player, 4, 0);
        });

        await WaitForState(boss, BossEncounterState.Fighting);
        await Server.WaitPost(() =>
        {
            _moves.Stop(boss);
            Hurt(boss, LethalDamage, player);
        });

        await RunSeconds(0.1f);
    }

    /// <summary>
    /// У этих игроков нет рук, поэтому и тикеты лежат на полу.
    /// </summary>
    private void AssertReward(int tickets, params (string Prototype, int Count)[] loot)
    {
        var paid = SEntMan.AllEntities<StackComponent>()
            .Where(x => x.Comp.StackTypeId == Tickets)
            .Sum(x => x.Comp.Count);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(paid, Is.EqualTo(tickets));

            foreach (var (prototype, count) in loot)
            {
                var found = SEntMan.AllEntities<MetaDataComponent>()
                    .Count(x => x.Comp.EntityPrototype?.ID == prototype);
                Assert.That(found, Is.EqualTo(count), prototype);
            }
        }
    }
}
