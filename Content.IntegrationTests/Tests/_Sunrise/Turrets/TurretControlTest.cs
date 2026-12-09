using Content.Server._Sunrise.Turrets;
using Content.Shared._Sunrise.Turrets;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Components;
using Content.Shared.Silicons.StationAi;
using Content.Shared.Turrets;
using Content.Shared.Weapons.Ranged.Components;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._Sunrise.Turrets;

[TestFixture]
[NonParallelizable]
public sealed class TurretControlTest
{
    [TestPrototypes]
    private const string Prototypes = """
        - type: turretControl
          id: SunriseTestTurretControlLow
          priority: 1
          targetWhitelist:
            components:
            - HumanoidProfile
          fireMode: BulletEnergyTurretLaser

        - type: turretControl
          id: SunriseTestTurretControlHigh
          priority: 2
          targetBlacklist:
            components:
            - HumanoidProfile
          fireMode: BulletEnergyTurretDisabler
        """;

    [Test]
    public async Task IndependentControllersSwitchPolicyAndRestoreOriginalState()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        await server.WaitAssertion(() =>
        {
            var containers = server.System<SharedContainerSystem>();
            (EntityUid Core, EntityUid Brain) CreateController(string profile)
            {
                var core = em.SpawnEntity("PlayerStationAiEmpty", map.GridCoords);
                var brain = em.SpawnEntity("StationAiBrain", map.GridCoords);
                em.RemoveComponent<InputMoverComponent>(brain);
                containers.Insert(brain, containers.GetContainer(core, StationAiCoreComponent.Container));
                em.AddComponent<StationAiTurretControllerComponent>(core).Profile = profile;
                return (core, brain);
            }

            var low = CreateController("SunriseTestTurretControlLow");
            var turret = em.SpawnEntity("WeaponEnergyTurretAI", map.GridCoords);
            var human = em.SpawnEntity("MobHuman", map.GridCoords);
            var mouse = em.SpawnEntity("MobMouse", map.GridCoords);
            var pai = em.SpawnEntity("PersonalAI", map.GridCoords);
            var control = server.System<TurretControlSystem>();
            var targeting = server.System<SharedTurretControlSystem>();
            var modes = em.GetComponent<BatteryWeaponFireModesComponent>(turret);
            var deployable = em.GetComponent<DeployableTurretComponent>(turret);
            Assert.That(deployable.Enabled, Is.False);
            Assert.That(modes.CurrentFireMode, Is.Zero);

            control.RefreshControl();
            var active = em.GetComponent<TurretControlComponent>(turret);
            Assert.That(active.Controller, Is.EqualTo(low.Core));
            Assert.That(deployable.Enabled, Is.True);
            Assert.That(modes.CurrentFireMode, Is.EqualTo(1));
            Assert.That(targeting.IsValidTarget((turret, active), human), Is.True);
            Assert.That(targeting.IsValidTarget((turret, active), mouse), Is.False);
            Assert.That(targeting.IsValidTarget((turret, active), pai), Is.False);

            var high = CreateController("SunriseTestTurretControlHigh");
            control.RefreshControl();
            Assert.That(active.Controller, Is.EqualTo(high.Core));
            Assert.That(modes.CurrentFireMode, Is.Zero);
            Assert.That(targeting.IsValidTarget((turret, active), human), Is.False);
            Assert.That(targeting.IsValidTarget((turret, active), mouse), Is.True);
            Assert.That(targeting.IsValidTarget((turret, active), pai), Is.False);

            var equal = CreateController("SunriseTestTurretControlHigh");
            control.RefreshControl();
            Assert.That(active.Controller, Is.EqualTo(high.Core));
            em.RemoveComponent<StationAiTurretControllerComponent>(high.Core);
            control.RefreshControl();
            Assert.That(active.Controller, Is.EqualTo(equal.Core));
            em.RemoveComponent<StationAiTurretControllerComponent>(equal.Core);
            control.RefreshControl();
            Assert.That(active.Controller, Is.EqualTo(low.Core));
            Assert.That(modes.CurrentFireMode, Is.EqualTo(1));

            server.System<MobStateSystem>().ChangeMobState(low.Brain, MobState.Dead);
            control.RefreshControl();
            Assert.That(em.HasComponent<TurretControlComponent>(turret), Is.False);
            Assert.That(deployable.Enabled, Is.False);
            Assert.That(modes.CurrentFireMode, Is.Zero);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task RemovingControlComponentRestoresTurretImmediately()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        await server.WaitAssertion(() =>
        {
            var core = em.SpawnEntity("PlayerStationAiEmpty", map.GridCoords);
            var brain = em.SpawnEntity("StationAiBrain", map.GridCoords);
            em.RemoveComponent<InputMoverComponent>(brain);
            var containers = server.System<SharedContainerSystem>();
            containers.Insert(brain, containers.GetContainer(core, StationAiCoreComponent.Container));
            em.AddComponent<StationAiTurretControllerComponent>(core).Profile = "SunriseTestTurretControlLow";
            var turret = em.SpawnEntity("WeaponEnergyTurretAI", map.GridCoords);
            server.System<TurretControlSystem>().RefreshControl();
            Assert.That(em.GetComponent<BatteryWeaponFireModesComponent>(turret).CurrentFireMode, Is.EqualTo(1));
            em.RemoveComponent<TurretControlComponent>(turret);
            Assert.That(em.GetComponent<BatteryWeaponFireModesComponent>(turret).CurrentFireMode, Is.Zero);
            Assert.That(em.GetComponent<DeployableTurretComponent>(turret).Enabled, Is.False);
        });
        await pair.CleanReturnAsync();
    }
}
