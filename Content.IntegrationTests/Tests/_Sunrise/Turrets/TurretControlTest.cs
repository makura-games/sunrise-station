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
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._Sunrise.Turrets;

[TestFixture]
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

    private static (EntityUid Core, EntityUid Brain) CreateController(
        IEntityManager em,
        SharedContainerSystem containers,
        EntityCoordinates coords,
        string profile)
    {
        var core = em.SpawnEntity("PlayerStationAiEmpty", coords);
        var brain = em.SpawnEntity("StationAiBrain", coords);
        em.RemoveComponent<InputMoverComponent>(brain);
        containers.Insert(brain, containers.GetContainer(core, StationAiCoreComponent.Container));
        em.AddComponent<StationAiTurretControllerComponent>(core).Profile = profile;
        return (core, brain);
    }

    [Test]
    public async Task HigherPriorityControllerOverridesAndTieKeepsExisting()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var containers = server.System<SharedContainerSystem>();
        var control = server.System<TurretControlSystem>();
        var map = await pair.CreateTestMap();
        EntityUid turret = default;
        (EntityUid Core, EntityUid Brain) low = default, high = default, equal = default;

        await server.WaitPost(() =>
        {
            low = CreateController(em, containers, map.GridCoords, "SunriseTestTurretControlLow");
            turret = em.SpawnEntity("WeaponEnergyTurretAI", map.GridCoords);
        });

        await server.WaitAssertion(() =>
        {
            Assert.That(em.GetComponent<DeployableTurretComponent>(turret).Enabled, Is.False);
            Assert.That(em.GetComponent<BatteryWeaponFireModesComponent>(turret).CurrentFireMode, Is.Zero);
        });

        await server.WaitPost(() => control.RefreshControl());
        await server.WaitAssertion(() =>
        {
            var active = em.GetComponent<TurretControlComponent>(turret);
            Assert.That(active.Controller, Is.EqualTo(low.Core));
            Assert.That(em.GetComponent<DeployableTurretComponent>(turret).Enabled, Is.True);
            Assert.That(em.GetComponent<BatteryWeaponFireModesComponent>(turret).CurrentFireMode, Is.EqualTo(1));
        });

        await server.WaitPost(() =>
        {
            high = CreateController(em, containers, map.GridCoords, "SunriseTestTurretControlHigh");
            control.RefreshControl();
        });
        await server.WaitAssertion(() =>
        {
            Assert.That(em.GetComponent<TurretControlComponent>(turret).Controller, Is.EqualTo(high.Core));
            Assert.That(em.GetComponent<BatteryWeaponFireModesComponent>(turret).CurrentFireMode, Is.Zero);
        });

        await server.WaitPost(() =>
        {
            equal = CreateController(em, containers, map.GridCoords, "SunriseTestTurretControlHigh");
            control.RefreshControl();
        });
        await server.WaitAssertion(() =>
            Assert.That(em.GetComponent<TurretControlComponent>(turret).Controller, Is.EqualTo(high.Core)));

        await server.WaitPost(() =>
        {
            em.RemoveComponent<StationAiTurretControllerComponent>(high.Core);
            control.RefreshControl();
        });
        await server.WaitAssertion(() =>
            Assert.That(em.GetComponent<TurretControlComponent>(turret).Controller, Is.EqualTo(equal.Core)));

        await server.WaitPost(() =>
        {
            em.RemoveComponent<StationAiTurretControllerComponent>(equal.Core);
            control.RefreshControl();
        });
        await server.WaitAssertion(() =>
        {
            Assert.That(em.GetComponent<TurretControlComponent>(turret).Controller, Is.EqualTo(low.Core));
            Assert.That(em.GetComponent<BatteryWeaponFireModesComponent>(turret).CurrentFireMode, Is.EqualTo(1));
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ControllerFiltersTargetsAndRestoresOnBrainDeath()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var containers = server.System<SharedContainerSystem>();
        var control = server.System<TurretControlSystem>();
        var targeting = server.System<SharedTurretControlSystem>();
        var map = await pair.CreateTestMap();
        EntityUid turret = default, human = default, mouse = default, pai = default;
        (EntityUid Core, EntityUid Brain) controller = default;

        await server.WaitPost(() =>
        {
            controller = CreateController(em, containers, map.GridCoords, "SunriseTestTurretControlLow");
            turret = em.SpawnEntity("WeaponEnergyTurretAI", map.GridCoords);
            human = em.SpawnEntity("MobHuman", map.GridCoords);
            mouse = em.SpawnEntity("MobMouse", map.GridCoords);
            pai = em.SpawnEntity("PersonalAI", map.GridCoords);
            control.RefreshControl();
        });

        await server.WaitAssertion(() =>
        {
            var active = em.GetComponent<TurretControlComponent>(turret);
            Assert.That(targeting.IsValidTarget((turret, active), human), Is.True);
            Assert.That(targeting.IsValidTarget((turret, active), mouse), Is.False);
            Assert.That(targeting.IsValidTarget((turret, active), pai), Is.False);
        });

        await server.WaitPost(() =>
        {
            server.System<MobStateSystem>().ChangeMobState(controller.Brain, MobState.Dead);
            control.RefreshControl();
        });

        await server.WaitAssertion(() =>
        {
            Assert.That(em.HasComponent<TurretControlComponent>(turret), Is.False);
            Assert.That(em.GetComponent<DeployableTurretComponent>(turret).Enabled, Is.False);
            Assert.That(em.GetComponent<BatteryWeaponFireModesComponent>(turret).CurrentFireMode, Is.Zero);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task RemovingControlComponentRestoresTurretImmediately()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var containers = server.System<SharedContainerSystem>();
        var map = await pair.CreateTestMap();
        EntityUid turret = default;

        await server.WaitPost(() =>
        {
            CreateController(em, containers, map.GridCoords, "SunriseTestTurretControlLow");
            turret = em.SpawnEntity("WeaponEnergyTurretAI", map.GridCoords);
            server.System<TurretControlSystem>().RefreshControl();
        });

        await server.WaitAssertion(() =>
            Assert.That(em.GetComponent<BatteryWeaponFireModesComponent>(turret).CurrentFireMode, Is.EqualTo(1)));

        await server.WaitPost(() => em.RemoveComponent<TurretControlComponent>(turret));

        await server.WaitAssertion(() =>
        {
            Assert.That(em.GetComponent<BatteryWeaponFireModesComponent>(turret).CurrentFireMode, Is.Zero);
            Assert.That(em.GetComponent<DeployableTurretComponent>(turret).Enabled, Is.False);
        });

        await pair.CleanReturnAsync();
    }
}
