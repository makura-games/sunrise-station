#nullable enable
using System.Linq;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.IntegrationTests.Tests._Sunrise.Helpers;
using Content.Server._Sunrise.Encounters;
using Content.Shared._Sunrise.Encounters;
using Content.Shared.Interaction;
using Content.Shared.Vehicle.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._Sunrise.Encounters;

/// <summary>
/// Как босса вызывают прикосновением и что становится с вещью, когда бой окончен.
/// </summary>
[TestOf(typeof(BossSummonSystem))]
public sealed class BossSummonTest : SurfaceFixture
{
    private const string Relic = "SunriseBossSummonTestRelic";
    private const string Remains = "SunriseBossSummonTestRemains";
    private const string Boss = "SunriseBossSummonTestBoss";
    private const string Tumor = "SunrisePulsingTumor";
    private const string TumorRemains = "SunrisePulsingTumorRemains";
    private const string Pandora = "SunriseMobPandora";

    [TestPrototypes]
    private const string Prototypes = $@"
- type: entity
  id: {Boss}
  parent: SunriseBossTestBoss
  components:
  - type: BossEncounter
    resetDelay: 1
    fullResetDelay: 2

- type: entity
  id: {Remains}

- type: entity
  id: {Relic}
  components:
  - type: Appearance
  - type: BossSummon
    boss: {Boss}
    delay: 0.5
    remains: {Remains}
";

    [SidedDependency(Side.Server)] private readonly SharedAppearanceSystem _appearance = default!;
    [SidedDependency(Side.Server)] private readonly SharedInteractionSystem _interaction = default!;
    [SidedDependency(Side.Server)] private readonly VehicleSystem _vehicle = default!;

    [Test]
    public async Task UninterruptedTouchSummonsOneBossForEveryone()
    {
        var first = await AddPlayer(1, 0);
        var second = await AddPlayer(0, 1);
        var relic = await SpawnAtPosition(Relic, At(0, 0));

        await Server.WaitPost(() => _interaction.InteractHand(first, relic));
        await RunServer(0.2f);
        await Server.WaitPost(() => MoveTo(first, 2, 0));
        await RunServer(1);

        await Server.WaitAssertion(() =>
        {
            Assert.That(Find(Boss), Is.Empty, "The player stepped away too early");

            MoveTo(first, 1, 0);
            _interaction.InteractHand(first, relic);
            _interaction.InteractHand(second, relic);
        });

        await RunServer(1);
        await Server.WaitAssertion(() => Assert.That(Find(Boss), Has.Count.EqualTo(1)));
    }

    [Test]
    public async Task DriverSummonsTheBossWithoutLeavingTheVehicle()
    {
        var driver = await AddPlayer(1, 0);
        var vehicle = await SpawnAtPosition(Vehicle, At(1, 0));
        var relic = await SpawnAtPosition(Relic, At(0, 0));

        await Server.WaitAssertion(() =>
        {
            Assert.That(_vehicle.TryEnter(vehicle, driver), Is.True);
            _interaction.InteractHand(vehicle, relic);
        });

        await RunServer(1);
        await Server.WaitAssertion(() => Assert.That(Find(Boss), Has.Count.EqualTo(1)));
    }

    [Test]
    public async Task VictoryLeavesOnlyTheRemains()
    {
        var player = await AddPlayer(1, 0);
        var (relic, boss) = await Summon(player);

        await Server.WaitPost(() => Damage(boss, LethalDamage, player));
        await Server.WaitRunTicks(2);

        await Server.WaitAssertion(() =>
        {
            using (Assert.EnterMultipleScope())
            {
                Assert.That(SEntMan.Deleted(relic), Is.True);
                Assert.That(Find(Remains).Select(GetTile), Is.EqualTo(new[] { Vector2i.Zero }));
            }
        });
    }

    // Игроки ушли с арены, либо администратор удалил босса
    [TestCase(false)]
    [TestCase(true)]
    public async Task RelicWaitsForTheNextTry(bool deleted)
    {
        var player = await AddPlayer(1, 0);
        var (relic, boss) = await Summon(player);

        await Server.WaitPost(() =>
        {
            if (deleted)
                SDeleteNow(boss);
            else
                MoveTo(player, 12, 12);
        });

        await PoolManager.WaitUntil(Server, () => SEntMan.Deleted(boss));
        await Server.WaitAssertion(() =>
        {
            Assert.That(_appearance.TryGetData<bool>(relic, BossSummonVisuals.Active, out var active), Is.True);
            Assert.That(active, Is.False, "The relic still looks as if the boss were here");

            MoveTo(player, 1, 0);
            _interaction.InteractHand(player, relic);
        });

        await RunServer(1);
        await Server.WaitAssertion(() => Assert.That(Find(Boss), Has.Count.EqualTo(1)));
    }

    [Test]
    public async Task PandoraComesFromTheTumorAndTakesItWithHer()
    {
        var player = await AddPlayer(1, 0);
        await Server.WaitPost(() => _interaction.InteractHand(player, SSpawnAtPosition(Tumor, At(0, 0))));

        await RunServer(2);
        await Server.WaitAssertion(() => Assert.That(Find(Pandora), Is.Empty, "Two seconds are not enough"));

        await RunServer(2);
        await Server.WaitAssertion(() =>
        {
            Damage(Find(Pandora).Single(), LethalDamage, player);
            Assert.That(CountTickets(player), Is.EqualTo(150));
        });

        await Server.WaitRunTicks(2);
        await Server.WaitAssertion(() =>
        {
            using (Assert.EnterMultipleScope())
            {
                Assert.That(Find(Tumor), Is.Empty);
                Assert.That(Find(TumorRemains), Has.Count.EqualTo(1));
            }
        });
    }

    /// <summary>
    /// Вызывает босса и ждёт начала боя.
    /// </summary>
    private async Task<(EntityUid Relic, EntityUid Boss)> Summon(EntityUid player)
    {
        EntityUid relic = default, boss = default;
        await Server.WaitPost(() =>
        {
            relic = SSpawnAtPosition(Relic, At(0, 0));
            _interaction.InteractHand(player, relic);
        });

        await RunServer(1);
        await Server.WaitAssertion(() => boss = Find(Boss).Single());
        await PoolManager.WaitUntil(
            Server,
            () => SComp<BossEncounterComponent>(boss).State == BossEncounterState.Fighting);

        return (relic, boss);
    }
}
