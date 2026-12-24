#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.IntegrationTests.Tests._Sunrise.Helpers;
using Content.Server._Sunrise.MapMarkers;
using Content.Server._Sunrise.OreVents;
using Content.Server.Power.EntitySystems;
using Content.Shared._Sunrise.OreVents;
using Content.Shared.Construction.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Mining;
using Content.Shared.Random;
using Content.Shared.Stacks;
using Content.Shared.Vehicle.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Sunrise.OreVents;

/// <summary>
/// Путь рудной жилы: раздача руд, обследование, бурение под атакой и добыча.
/// </summary>
[TestOf(typeof(OreVentSystem))]
public sealed class OreVentTest : SurfaceFixture
{
    private const string SmallVent = "SunriseOreVentTestSmall";
    private const string MediumVent = "SunriseOreVentTestMedium";
    private const string Rig = "SunriseOreVentTestRig";
    private const string Box = "SunriseOreVentTestBox";
    private const string Ore = "SteelOre1";

    private const string Drone = "SunriseVentDrone";
    private const string BoughtRig = "SunriseVentDrillRig";
    private const string Flatpack = "SunriseVentDrillRigFlatpack";
    private const string Multitool = "Multitool";
    private const string Scanner = "MineralScannerUnpowered";

    // Оборона - один моб через секунду после начала. В ящик помещается одна стопка руды.
    [TestPrototypes]
    private const string Prototypes = $@"
- type: weightedRandomOre
  id: SunriseOreVentTestPool
  weights:
    OreSteel: 1

- type: waveDefense
  id: SunriseOreVentTestDefense
  mobs:
    id: {Mob}
  waves: 1
  mobsPerWave: 1
  startDelay: 0.5
  minSpawnRange: 2
  maxSpawnRange: 3
  playerClearance: 0
  spawnEffect: SunriseEffectWaveSpawn
  spawnDelay: 0.5

- type: entity
  parent: OreBox
  id: {Box}
  components:
  - type: Storage
    grid:
    - 0,0,1,1

- type: entity
  parent: SunriseOreVentSmall
  id: {SmallVent}
  components: &components
  - type: OreVent
    defense: SunriseOreVentTestDefense
    workTime: 1
    retryCooldown: 2
    pool: SunriseOreVentTestPool
    oreKinds: 1
    outputInterval: 1
    outputAmount: 20
    box: {Box}

- type: entity
  parent: SunriseOreVentMedium
  id: {MediumVent}
  components: *components

- type: entity
  parent: SunriseVentDrillRig
  id: {Rig}
  components:
  - type: OreVentRig
    powerGrace: 1
";

    [SidedDependency(Side.Server)] private readonly PowerReceiverSystem _power = default!;
    [SidedDependency(Side.Server)] private readonly SharedHandsSystem _hands = default!;
    [SidedDependency(Side.Server)] private readonly SharedInteractionSystem _interaction = default!;
    [SidedDependency(Side.Server)] private readonly SharedTransformSystem _transform = default!;
    [SidedDependency(Side.Server)] private readonly VehicleSystem _vehicle = default!;

    [TestCase("SunriseOreVentPoolCommon", new[]
    {
        "SunriseOreVentSmall", "SunriseOreVentSmall", "SunriseOreVentSmall",
        "SunriseOreVentMedium", "SunriseOreVentMedium",
    })]
    [TestCase("SunriseOreVentPoolLarge", new[] { "SunriseOreVentLarge", "SunriseOreVentLarge" })]
    [RunOnSide(Side.Server)]
    public void EveryOreGetsItsShareOfVents(string pool, string[] vents)
    {
        var shares = SProtoMan.Index<WeightedRandomOrePrototype>(pool).Weights;

        // Колода кончается вместе с жилами карты, и следующим достаётся новая такая же
        for (var round = 0; round < 20; round++)
        {
            var dealt = new Dictionary<ProtoId<OrePrototype>, float>();
            foreach (var id in vents)
            {
                var vent = SComp<OreVentComponent>(SSpawnAtPosition(id, At(0, 0)));
                Assert.That(vent.Ores, Has.Count.EqualTo(vent.OreKinds));

                foreach (var ore in vent.Ores.Keys)
                {
                    dealt[ore] = dealt.GetValueOrDefault(ore) + 1f;
                }
            }

            Assert.That(dealt, Is.EquivalentTo(shares));
        }
    }

    [Test]
    public async Task DroneOpensSmallVent()
    {
        var miner = await AddMiner();
        var vent = await SpawnAtPosition(SmallVent, At(0, 0));

        await Scan(miner, vent);
        await Server.WaitAssertion(() =>
        {
            using (Assert.EnterMultipleScope())
            {
                Assert.That(GetState(vent), Is.EqualTo(OreVentState.Discovered));
                Assert.That(SEntMan.HasComponent<MapMarkerComponent>(vent), Is.True);
                Assert.That(CountTickets(miner), Is.EqualTo(20));
                Assert.That(Find(Drone), Is.Empty);
            }
        });

        await Scan(miner, vent);
        await Server.WaitAssertion(() =>
        {
            Assert.That(GetState(vent), Is.EqualTo(OreVentState.Defending));
            Assert.That(Find(Drone), Has.Count.EqualTo(1));
        });

        await KillWave(miner);
        await Server.WaitAssertion(() =>
        {
            using (Assert.EnterMultipleScope())
            {
                Assert.That(GetState(vent), Is.EqualTo(OreVentState.Tapped));
                Assert.That(CountTickets(miner), Is.EqualTo(20 + 100));
                Assert.That(Find(Drone), Is.Empty);
            }
        });
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task VentRestsAfterLosingDrone(bool deleted)
    {
        var miner = await AddMiner();
        var vent = await SpawnAtPosition(SmallVent, At(0, 0));
        await Scan(miner, vent);
        await Scan(miner, vent);

        await Server.WaitAssertion(() =>
        {
            var drone = Find(Drone).Single();
            if (deleted)
                SDeleteNow(drone);
            else
                Damage(drone, LethalDamage);

            Assert.That(GetState(vent), Is.EqualTo(OreVentState.Discovered));
        });

        await Scan(miner, vent);
        await Server.WaitAssertion(() =>
        {
            Assert.That(GetState(vent), Is.EqualTo(OreVentState.Discovered), "The vent must rest");
            Assert.That(CountTickets(miner), Is.EqualTo(20), "The defense was lost");
        });

        await RunServer(1f);
        await Scan(miner, vent);
        await Server.WaitAssertion(() => Assert.That(GetState(vent), Is.EqualTo(OreVentState.Defending)));
    }

    [Test]
    public async Task TappedVentFillsTheBoxAndStops()
    {
        var miner = await AddMiner();
        var vent = await SpawnAtPosition(SmallVent, At(0, 0));
        await Scan(miner, vent);
        await Scan(miner, vent);
        await KillWave(miner);

        // За это время жила выдала бы уже сотню
        await RunServer(5f);
        await Server.WaitAssertion(() =>
        {
            var box = Find(Box).Single();
            var ore = Find(Ore).Single();

            Assert.That(SComp<TransformComponent>(ore).ParentUid, Is.EqualTo(box));
            Assert.That(SComp<StackComponent>(ore).Count, Is.EqualTo(30));

            SDeleteNow(box);
        });

        await RunServer(2.5f);
        await Server.WaitAssertion(() => Assert.That(Find(Ore), Is.Empty, "Nothing falls to the ground without a box"));
    }

    [Test]
    public async Task RigOpensBigVent()
    {
        var miner = await AddMiner();
        var vent = await SpawnAtPosition(MediumVent, At(0, 0));
        await Scan(miner, vent);
        await Scan(miner, vent);
        await Server.WaitAssertion(() =>
        {
            Assert.That(GetState(vent), Is.EqualTo(OreVentState.Discovered), "A drone must not help here");
            Assert.That(Find(Drone), Is.Empty);
        });

        var rig = await SpawnAtPosition(Rig, At(0, 0));
        await Activate(miner, rig);
        await Server.WaitAssertion(() =>
            Assert.That(GetState(vent), Is.EqualTo(OreVentState.Discovered), "The rig has no power"));

        await SetPowered(rig, true);
        await Server.WaitPost(() => _transform.Unanchor(rig));
        await Activate(miner, rig);
        await Server.WaitAssertion(() =>
        {
            Assert.That(GetState(vent), Is.EqualTo(OreVentState.Discovered), "The rig is not anchored");
            Assert.That(_transform.AnchorEntity(rig), Is.True);
        });

        await Activate(miner, rig);
        await Server.WaitAssertion(() =>
        {
            Assert.That(GetState(vent), Is.EqualTo(OreVentState.Defending));

            var attempt = new UnanchorAttemptEvent(miner, miner);
            SEntMan.EventBus.RaiseLocalEvent(rig, attempt);
            Assert.That(attempt.Cancelled, Is.True, "A working rig must stay in place");
        });

        await KillWave(miner);
        await Server.WaitAssertion(() =>
        {
            Assert.That(GetState(vent), Is.EqualTo(OreVentState.Tapped));
            Assert.That(CountTickets(miner), Is.EqualTo(20 + 200));
            Assert.That(SEntMan.Deleted(rig), Is.True, "The rig becomes the pump");
        });
    }

    [TestCase(0.5f, OreVentState.Defending)]
    [TestCase(1.5f, OreVentState.Discovered)]
    public async Task RigSurvivesOnlyShortBlackout(float seconds, OreVentState state)
    {
        var miner = await AddMiner();
        var vent = await SpawnAtPosition(MediumVent, At(0, 0));
        var rig = await SpawnAtPosition(Rig, At(0, 0));
        await SetPowered(rig, true);

        // Буровая и сама умеет обследовать жилу, на которой стоит
        await Activate(miner, rig);
        await Server.WaitAssertion(() => Assert.That(GetState(vent), Is.EqualTo(OreVentState.Discovered)));
        await Activate(miner, rig);
        await Server.WaitAssertion(() => Assert.That(GetState(vent), Is.EqualTo(OreVentState.Defending)));

        await SetPowered(rig, false);
        await RunServer(seconds);
        await SetPowered(rig, true);
        await RunServer(1.5f);

        await Server.WaitAssertion(() =>
        {
            Assert.That(GetState(vent), Is.EqualTo(state));
            Assert.That(SEntMan.Deleted(rig), Is.False, "The rig must stay for the next attempt");
        });
    }

    [Test]
    public async Task VehicleStartsTheRigForItsDriver()
    {
        var driver = await AddPlayer(1, 0);
        var vent = await SpawnAtPosition(MediumVent, At(0, 0));
        var rig = await SpawnAtPosition(Rig, At(0, 0));
        var vehicle = await SpawnAtPosition(Vehicle, At(1, 0));
        await SetPowered(rig, true);
        await Server.WaitAssertion(() => Assert.That(_vehicle.TryEnter(vehicle, driver), Is.True));

        await Activate(vehicle, rig);
        await Server.WaitAssertion(() =>
        {
            Assert.That(GetState(vent), Is.EqualTo(OreVentState.Discovered));
            Assert.That(CountTickets(driver), Is.EqualTo(20));
        });

        await Activate(vehicle, rig);
        await Server.WaitAssertion(() => Assert.That(GetState(vent), Is.EqualTo(OreVentState.Defending)));
    }

    [Test]
    public async Task RigIsUnpackedRightOnTheVent()
    {
        var miner = await AddMiner();
        await SpawnAtPosition(MediumVent, At(0, 0));

        await Server.WaitAssertion(() =>
        {
            var flatpack = SSpawnAtPosition(Flatpack, At(0, 0));
            var multitool = SSpawnAtPosition(Multitool, At(1, 0));
            _interaction.InteractUsing(miner, multitool, flatpack, At(0, 0));

            var rig = Find(BoughtRig).Single();
            Assert.That(GetTile(rig), Is.EqualTo(Vector2i.Zero));
            Assert.That(SComp<TransformComponent>(rig).Anchored, Is.True);
        });
    }

    private async Task<EntityUid> AddMiner()
    {
        var miner = await AddPlayer(1, 0);
        await Server.WaitAssertion(() =>
            Assert.That(_hands.TryPickupAnyHand(miner, SSpawnAtPosition(Scanner, At(1, 0))), Is.True));

        return miner;
    }

    /// <summary>
    /// Щёлкает по жиле сканером и ждёт, пока шахтёр закончит работу.
    /// </summary>
    private async Task Scan(EntityUid miner, EntityUid vent)
    {
        await Server.WaitAssertion(() =>
        {
            Assert.That(_hands.TryGetActiveItem(miner, out var scanner), Is.True);
            _interaction.InteractUsing(miner, scanner!.Value, vent, At(0, 0));
        });
        await RunServer(1.3f);
    }

    /// <summary>
    /// Щёлкает по буровой и ждёт, пока шахтёр закончит работу.
    /// </summary>
    private async Task Activate(EntityUid miner, EntityUid rig)
    {
        await Server.WaitPost(() => _interaction.InteractionActivate(miner, rig));
        await RunServer(1.3f);
    }

    /// <summary>
    /// Дожидается единственной волны, убивает её и ждёт конца обороны.
    /// </summary>
    private async Task KillWave(EntityUid miner)
    {
        await PoolManager.WaitUntil(Server, () => Find(Mob).Count > 0);
        await Server.WaitPost(() => Damage(Find(Mob).Single(), LethalDamage, miner));
        await RunServer(1f);
    }

    private async Task SetPowered(EntityUid rig, bool powered)
    {
        await Server.WaitPost(() => _power.SetNeedsPower(rig, !powered));
        await Server.WaitRunTicks(2);
    }

    private OreVentState GetState(EntityUid vent)
    {
        return SComp<OreVentComponent>(vent).State;
    }
}
