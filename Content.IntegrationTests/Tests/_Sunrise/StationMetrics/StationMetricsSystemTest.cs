using System.Numerics;
using Content.IntegrationTests.Fixtures;
using Content.Server._Sunrise.StationMetrics;
using Content.Server._Sunrise.Storyteller.Components;
using Content.Server.Atmos.Monitor.Components;
using Content.Shared._Sunrise.Storyteller.Prototypes;
using Content.Shared.Atmos.Monitor;
using Content.Shared.Emag.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Mind;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Components;
using Content.Shared.Power.EntitySystems;
using Content.Shared.Roles;
using Content.Shared.Silicons.StationAi;
using Content.Shared.Station.Components;
using Content.Shared.Vehicle.Components;
using Content.Shared.Vehicle.Systems;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;
using Robust.UnitTesting.Pool;

namespace Content.IntegrationTests.Tests._Sunrise.StationMetrics;

#pragma warning disable RA0002 // Тест напрямую готовит состав станции.
[TestFixture]
[TestOf(typeof(StationMetricsSystem))]
public sealed class StationMetricsSystemTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = false, Dirty = true };

    /// <summary>
    /// Вооружённый и рабочий мехи усиливают станцию, а мех под управлением антагониста — нет.
    /// </summary>
    [Test]
    public async Task MechsAreClassifiedByEquipmentAndPilot()
    {
        var map = await Pair.CreateTestMap();
        var metrics = Server.System<StationMetricsSystem>();
        var vehicles = Server.System<VehicleSystem>();
        EntityUid grid = default;
        EntityUid paddy = default;

        await Server.WaitPost(() =>
        {
            grid = CreateMainStation(map);
            paddy = SEntMan.SpawnEntity("MechPaddyFilled", At(grid, 0));
            SEntMan.SpawnEntity("MechSecPod", At(grid, 3));
            SEntMan.SpawnEntity("MechRipleyBattery", At(grid, 6));
        });
        await Pair.RunTicksSync(5);

        await Server.WaitAssertion(() =>
        {
            var snapshot = metrics.ComputeSnapshot();
            Assert.Multiple(() =>
            {
                Assert.That(snapshot.StationCombatMechCount, Is.EqualTo(2));
                Assert.That(snapshot.StationUtilityMechCount, Is.EqualTo(1));
                Assert.That(snapshot.HostileMechCount, Is.Zero);
                Assert.That(snapshot.MechCombatScore, Is.InRange(8.5f, 13f));
                Assert.That(snapshot.StrengthMechs, Is.GreaterThan(0f));
            });

            var pilot = SpawnCrew(At(grid, 0), "SecurityOfficer", "MindRoleTraitor");
            // Для проверки принадлежности меха нужен пилот без побочных эффектов блокировки рук.
            SEntMan.RemoveComponent<VehicleHandBlockerComponent>(paddy);
            Assert.That(vehicles.TryEnter(paddy, pilot), Is.True);

            snapshot = metrics.ComputeSnapshot();
            Assert.That(snapshot.StationCombatMechCount, Is.EqualTo(1));
            Assert.That(snapshot.HostileMechCount, Is.EqualTo(1));
            Assert.That(vehicles.TryExit(paddy), Is.True);
        });
        await Pair.RunTicksSync(2);
    }

    /// <summary>
    /// Прибытие, вооружение и гибель ОБР не меняют сигналы решений, хотя старая формула их учитывала.
    /// </summary>
    [Test]
    public async Task ErtDoesNotAffectDecisionSignals()
    {
        var map = await Pair.CreateTestMap();
        var metrics = Server.System<StationMetricsSystem>();
        var hands = Server.System<SharedHandsSystem>();
        var mobState = Server.System<MobStateSystem>();
        EntityUid grid = default;

        await Server.WaitPost(() =>
        {
            grid = CreateMainStation(map);
            SpawnCrew(At(grid, 0), "Passenger");
        });
        await Pair.RunTicksSync(2);

        await Server.WaitAssertion(() =>
        {
            var before = metrics.ComputeSnapshot();

            var armed = SpawnCrew(At(grid, 1), "ERTLeader");
            var gun = SEntMan.SpawnEntity("WeaponPistolMk58", At(grid, 1));
            Assert.That(hands.TryPickupAnyHand(armed, gun, checkActionBlocker: false), Is.True);
            mobState.ChangeMobState(SpawnCrew(At(grid, 2), "ERTSecurity"), MobState.Dead);

            var after = metrics.ComputeSnapshot();
            Assert.Multiple(() =>
            {
                Assert.That(after.ArmedCrewScore, Is.EqualTo(before.ArmedCrewScore + 1f));
                Assert.That(after.DeadCrewCount, Is.EqualTo(before.DeadCrewCount + 1));
                Assert.That(after.LegacyCrewStress, Is.GreaterThan(before.LegacyCrewStress));
                Assert.That(after.CrewStress, Is.EqualTo(before.CrewStress));
                Assert.That(after.StationStrength, Is.EqualTo(before.StationStrength));
            });

            mobState.ChangeMobState(SpawnCrew(At(grid, 3), "Passenger"), MobState.Dead);
            Assert.That(metrics.ComputeSnapshot().StressDead, Is.GreaterThan(after.StressDead));
        });
    }

    /// <summary>
    /// Траты копятся только по основной станции, а метрики доступны только для неё.
    /// </summary>
    [Test]
    public async Task CargoSpendingAndStationLookupUseMainStation()
    {
        var map = await Pair.CreateTestMap();
        var metrics = Server.System<StationMetricsSystem>();

        await Server.WaitAssertion(() =>
        {
            var grid = CreateMainStation(map);
            var station = SEntMan.GetComponent<StationMemberComponent>(grid).Station;
            var other = SEntMan.SpawnEntity(null, MapCoordinates.Nullspace);

            var spentBefore = metrics.ComputeSnapshot().CargoSpentTotal;
            foreach (var target in new[] { station, station, other })
            {
                var ev = new CargoFundsSpentEvent(target, 500);
                SEntMan.EventBus.RaiseEvent(EventSource.Local, ref ev);
            }

            Assert.Multiple(() =>
            {
                Assert.That(metrics.UpdateMetrics().CargoSpentTotal, Is.EqualTo(spentBefore + 1000));
                Assert.That(metrics.TryGetMetricsForStation(station, out _), Is.True);
                Assert.That(metrics.TryGetMetricsForStation(other, out _), Is.False);
            });
        });
    }

    /// <summary>
    /// Списки событий типов Рассказчика ссылаются на существующие метаданные и не противоречат друг другу.
    /// </summary>
    [Test]
    public async Task StorytellerTypeEventListsAreValid()
    {
        await Server.WaitAssertion(() =>
        {
            var proto = Server.ProtoMan;
            foreach (var type in proto.EnumeratePrototypes<StorytellerTypePrototype>())
            {
                Assert.That(type.AllowedEvents.Overlaps(type.BlockedEvents), Is.False, type.ID);
                foreach (var id in type.AllowedEvents)
                    Assert.That(proto.HasIndex<StorytellerMetadataPrototype>(id), Is.True, id);
                foreach (var id in type.BlockedEvents)
                    Assert.That(proto.HasIndex<StorytellerMetadataPrototype>(id), Is.True, id);
            }
        });
    }

    [Test]
    public async Task OnlyMainStationContributesAtmosAndPowerStress()
    {
        var map = await Pair.CreateTestMap();
        var metrics = Server.System<StationMetricsSystem>();
        await Server.WaitAssertion(() =>
        {
            var grid = CreateMainStation(map);
            var station = SEntMan.GetComponent<StationMemberComponent>(grid).Station;
            var sensor = SEntMan.SpawnEntity("AirSensor", At(grid, 1));
            SEntMan.GetComponent<AtmosMonitorComponent>(sensor).LastAlarmState = AtmosAlarmType.Danger;
            var apc = SEntMan.SpawnEntity("APCBasic", At(grid, 2));
            Server.System<SharedBatterySystem>().SetCharge(apc, 0);

            var main = metrics.ComputeSnapshot();
            Assert.That(main.AtmosphereUnsafeRatio, Is.Positive);
            Assert.That(main.PowerGridDeficitRatio, Is.Positive);

            SEntMan.RemoveComponent<MainStationComponent>(station);
            var other = metrics.ComputeSnapshot();
            Assert.That(other.AtmosphereUnsafeRatio, Is.Zero);
            Assert.That(other.PowerGridDeficitRatio, Is.Zero);
        });
    }

    private static EntityCoordinates At(EntityUid grid, int x)
    {
        return new EntityCoordinates(grid, new Vector2(x + 0.5f, 0.5f));
    }

    private EntityUid CreateMainStation(TestMapData map)
    {
        var maps = Server.System<SharedMapSystem>();
        var grid = maps.CreateGridEntity(map.MapId);
        for (var x = -3; x <= 10; x++)
        {
            for (var y = -3; y <= 3; y++)
            {
                maps.SetTile(grid, grid, new Vector2i(x, y), new Tile(1));
            }
        }

        var station = SEntMan.SpawnEntity(null, MapCoordinates.Nullspace);
        SEntMan.AddComponent<MainStationComponent>(station);
        SEntMan.AddComponent<StationDataComponent>(station).Grids.Add(grid);
        SEntMan.AddComponent<StationMemberComponent>(grid).Station = station;
        return grid;
    }

    private EntityUid SpawnCrew(EntityCoordinates coordinates, string job, string antagRole = null)
    {
        var minds = Server.System<SharedMindSystem>();
        var roles = Server.System<SharedRoleSystem>();
        var mob = SEntMan.SpawnEntity("MobHuman", coordinates);
        var mind = minds.CreateMind(null);
        minds.TransferTo(mind, mob);
        roles.MindAddJobRole(mind, silent: true, jobPrototype: job);
        if (antagRole != null)
            roles.MindAddRole(mind, antagRole, silent: true);

        return mob;
    }
}

[TestFixture]
public sealed class StationMetricsGhostTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = true, Dirty = true };

    [TestCase("StationAiBrain", "StationAi", StationMetricsConfig.SiliconAiScore)]
    [TestCase("PlayerBorgBattery", "Borg", StationMetricsConfig.SiliconUtilityBorgScore)]
    [TestCase("PlayerBorgSecurityBattery", "Borg", StationMetricsConfig.SiliconCombatBorgScore)]
    public async Task SiliconChangingSidesStopsSupportingStation(string prototype, string job, float score)
    {
        var map = await Pair.CreateTestMap();
        var metrics = Server.System<StationMetricsSystem>();
        var minds = Server.System<SharedMindSystem>();
        var roles = Server.System<SharedRoleSystem>();
        await Pair.RunTicksSync(3);
        await Server.WaitAssertion(() =>
        {
            var before = metrics.ComputeSnapshot();
            var silicon = SEntMan.SpawnEntity(prototype, map.GridCoords);
            if (job == "StationAi")
            {
                var core = SEntMan.SpawnEntity("PlayerStationAiEmpty", map.GridCoords);
                SEntMan.RemoveComponent<InputMoverComponent>(silicon);
                var containers = Server.System<SharedContainerSystem>();
                Assert.That(containers.Insert(silicon, containers.GetContainer(core, StationAiCoreComponent.Container)), Is.True);
            }

            var mind = minds.CreateMind(null);
            minds.TransferTo(mind, silicon);
            roles.MindAddJobRole(mind, silent: true, jobPrototype: job);
            Server.PlayerMan.SetAttachedEntity(ServerSession!, silicon);

            var loyal = metrics.ComputeSnapshot();
            Assert.That(loyal.CrewRosterCount, Is.EqualTo(before.CrewRosterCount + 1));
            Assert.That(loyal.LoyalAiCount, Is.EqualTo(job == "StationAi" ? 1 : 0));
            Assert.That(loyal.LoyalBorgCount, Is.EqualTo(job == "Borg" ? 1 : 0));
            Assert.That(loyal.SiliconCombatScore, Is.EqualTo(score));

            roles.MindAddRole(mind, "MindRoleSubvertedSilicon", silent: true);
            var hostile = metrics.ComputeSnapshot();
            Assert.That(hostile.HostileSiliconCount, Is.EqualTo(1));
            Assert.That(hostile.SiliconCombatScore, Is.Zero);
            Assert.That(hostile.LoudAntagonistCount, Is.EqualTo(score == StationMetricsConfig.SiliconUtilityBorgScore ? 0 : 1));

            SEntMan.EnsureComponent<EmaggedComponent>(silicon);
            var emagged = metrics.ComputeSnapshot();
            Assert.That(emagged.ActiveAntagonistCount, Is.EqualTo(1));
            Assert.That(emagged.LoudAntagonistCount, Is.EqualTo(1));
            Assert.That(emagged.StressLoudAntagonist, Is.EqualTo(2f));
        });
    }

    [Test]
    public async Task GhostWithAntagMindDoesNotAddStress()
    {
        var map = await Pair.CreateTestMap();
        var metrics = Server.System<StationMetricsSystem>();
        var minds = Server.System<SharedMindSystem>();
        await Server.WaitAssertion(() =>
        {
            var mob = SEntMan.SpawnEntity("MobHuman", map.GridCoords);
            var mind = minds.CreateMind(null);
            minds.TransferTo(mind, mob);
            Server.System<SharedRoleSystem>().MindAddRole(mind, "MindRoleNukeops", silent: true);
            Server.PlayerMan.SetAttachedEntity(ServerSession!, mob);
            Assert.That(metrics.ComputeSnapshot().LoudAntagonistCount, Is.EqualTo(1));

            var ghost = SEntMan.SpawnEntity("MobObserver", map.GridCoords);
            minds.TransferTo(mind, ghost);
            Server.PlayerMan.SetAttachedEntity(ServerSession!, ghost);
            var snapshot = metrics.ComputeSnapshot();
            Assert.That(snapshot.ActiveAntagonistCount, Is.Zero);
            Assert.That(snapshot.StressLoudAntagonist, Is.Zero);
        });
    }
}
