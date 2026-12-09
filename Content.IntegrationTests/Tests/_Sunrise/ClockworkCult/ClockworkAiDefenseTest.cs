using Content.Server._Sunrise.Turrets;
using Content.Shared._Sunrise.Turrets;
using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared._Sunrise.ClockworkCult.ItemEnchant;
using Content.Server.NPC.HTN;
using Content.Server.NPC.Systems;
using Content.Server.Turrets;
using Content.Shared.DeviceNetwork.Components;
using Content.Shared.DeviceNetwork.Events;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Components;
using Content.Shared.NPC.Components;
using Content.Shared.TurretController;
using Content.Shared.Silicons.StationAi;
using Content.Shared.Turrets;
using Content.Shared.Weapons.Misc;
using Content.Shared.Weapons.Ranged.Components;
using Robust.Client.GameObjects;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._Sunrise.ClockworkCult;

[TestFixture]
[NonParallelizable]
public sealed class ClockworkAiDefenseTest
{
    [Test]
    public async Task TurretVisualsRestoreAfterCultControl()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var client = pair.Client;
        var em = client.EntMan;
        await client.WaitAssertion(() =>
        {
            var turret = em.SpawnEntity("WeaponEnergyTurretAI", MapCoordinates.Nullspace);
            var appearance = client.System<AppearanceSystem>();
            var sprites = client.System<SpriteSystem>();
            var sprite = em.GetComponent<SpriteComponent>(turret);
            var component = em.GetComponent<AppearanceComponent>(turret);

            void Check(bool controlled, string mode, string state, Color color)
            {
                appearance.SetData(turret, TurretControlVisuals.Style, controlled ? "Clockwork" : "None");
                appearance.SetData(turret, BatteryWeaponFireModeVisuals.State, mode);
                appearance.OnChangeData(turret, sprite, component);
                Assert.That(sprites.TryGetLayer((turret, sprite), DeployableTurretVisuals.Weapon, out var layer, false), Is.True);
                Assert.That(sprites.LayerGetRsiState((turret, sprite), DeployableTurretVisuals.Weapon, default).ToString(), Is.EqualTo(state));
                Assert.That(layer.Color, Is.EqualTo(color));
                Assert.That(sprites.TryGetLayer((turret, sprite), "base", out var body, false), Is.True);
                Assert.That(body.Color, Is.EqualTo(controlled ? Color.FromHex("#FFD45A") : Color.White));
                Assert.That(sprites.TryGetLayer((turret, sprite), DeployableTurretVisuals.Turret, out var cover, false), Is.True);
                Assert.That(cover.Color, Is.EqualTo(body.Color));
            }

            Check(false, "BulletEnergyTurretDisabler", "stun", Color.White);
            Check(true, "BulletEnergyTurretLaser", "clockwork", Color.White);
            Check(false, "BulletEnergyTurretLaser", "lethal", Color.White);
            Check(false, "BulletEnergyTurretDisabler", "stun", Color.White);
            em.DeleteEntity(turret);
        });
        await pair.CleanReturnAsync();
    }

    [TestCase("SunriseClockworkSealDial")]
    [TestCase("SunriseClockworkSealUpper")]
    [TestCase("SunriseClockworkSealLower")]
    public async Task CelestialPartRejectsNonCultistForceGun(string prototype)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        await server.WaitAssertion(() =>
        {
            var user = em.SpawnEntity("MobHuman", map.GridCoords);
            var part = em.SpawnEntity(prototype, map.GridCoords);
            var gun = em.SpawnEntity("WeaponForceGun", map.GridCoords);
            Assert.That(server.System<SharedTetherGunSystem>().TryTether(gun, part, user), Is.False);
            Assert.That(em.HasComponent<TetheredComponent>(part), Is.False);
            em.EnsureComponent<ClockworkCultistComponent>(user);
            Assert.That(server.System<SharedTetherGunSystem>().TryTether(gun, part, user), Is.True);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task CultStructuresProvideVisionOnlyToCultAi()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        await server.WaitAssertion(() =>
        {
            var structure = em.SpawnEntity("SunriseAltarCredence", map.GridCoords);
            var ai = em.SpawnEntity("StationAiBrain", map.GridCoords);
            em.EnsureComponent<StationAiOverlayComponent>(ai);
            var target = em.SpawnEntity("SheetSteel1", map.GridCoords);
            var normal = new Content.Shared.Interaction.InRangeOverrideEvent(ai, target);
            em.EventBus.RaiseLocalEvent(ai, ref normal);
            Assert.That(normal.InRange, Is.False);
            em.EnsureComponent<ClockworkCultistComponent>(ai);
            var cult = new Content.Shared.Interaction.InRangeOverrideEvent(ai, target);
            em.EventBus.RaiseLocalEvent(ai, ref cult);
            Assert.That(cult.InRange, Is.True);
            em.DeleteEntity(structure);
            var removed = new Content.Shared.Interaction.InRangeOverrideEvent(ai, target);
            em.EventBus.RaiseLocalEvent(ai, ref removed);
            Assert.That(removed.InRange, Is.False);
        });
        await pair.CleanReturnAsync();
    }

    [TestCase(false, "removed")]
    [TestCase(true, "dead")]
    [TestCase(false, "destroyed")]
    public async Task ConvertedAiCapturesTurretsAndRestoresSettings(bool previouslyEnabled, string ending)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid core = default, brain = default, turret = default, cultist = default, outsider = default, pai = default;
        await server.WaitPost(() =>
        {
            core = em.SpawnEntity("PlayerStationAiEmpty", map.GridCoords);
            brain = em.SpawnEntity("StationAiBrain", map.GridCoords);
            // У тестового ИИ нет сессии: движение проверяется другими тестами, здесь нужен только перенос мозга.
            em.RemoveComponent<InputMoverComponent>(brain);
            var containers = server.System<SharedContainerSystem>();
            containers.Insert(brain, containers.GetContainer(core, StationAiCoreComponent.Container));
            cultist = em.SpawnEntity("MobHuman", map.GridCoords);
            outsider = em.SpawnEntity("MobHuman", map.GridCoords);
            pai = em.SpawnEntity("PersonalAI", map.GridCoords);
            em.RemoveComponent<NpcFactionMemberComponent>(outsider);
            em.EnsureComponent<ClockworkCultistComponent>(cultist);
            turret = em.SpawnEntity("WeaponEnergyTurretAI", map.GridCoords);
            server.System<DeployableTurretSystem>().TrySetState((turret, em.GetComponent<DeployableTurretComponent>(turret)), previouslyEnabled);
            em.EventBus.RaiseEvent(EventSource.Local, new ConvertSiliconToClockworkEvent(core, cultist));
        });
        await pair.RunSeconds(1);
        await server.WaitAssertion(() =>
        {
            Assert.That(em.GetComponent<DeployableTurretComponent>(turret).Enabled, Is.True);
            Assert.That(em.GetComponent<BatteryWeaponFireModesComponent>(turret).CurrentFireMode, Is.EqualTo(1));
            var settings = em.GetComponent<TurretTargetSettingsComponent>(turret);
            var targeting = server.System<TurretTargetSettingsSystem>();
            Assert.That(targeting.EntityIsTargetForTurret((turret, settings), cultist), Is.False);
            Assert.That(targeting.EntityIsTargetForTurret((turret, settings), outsider), Is.True);
            Assert.That(targeting.EntityIsTargetForTurret((turret, settings), pai), Is.False);

            var htn = em.GetComponent<HTNComponent>(turret);
            var candidates = server.System<NPCUtilitySystem>().GetEntities(htn.Blackboard, "NearbyGunTargets", bestOnly: false);
            Assert.That(candidates.Entities.ContainsKey(outsider), Is.True);
            Assert.That(candidates.Entities.ContainsKey(pai), Is.False);

            var network = em.GetComponent<DeviceNetworkComponent>(turret);
            var command = new DeviceNetworkPacketEvent<TurretControllerSetArmamentPayload>(
                0, null, 0, "test", (turret, network), new TurretControllerSetArmamentPayload { ArmamentState = -1 });
            em.EventBus.RaiseLocalEvent(turret, ref command);
            Assert.That(em.GetComponent<DeployableTurretComponent>(turret).Enabled, Is.True);
            Assert.That(em.GetComponent<BatteryWeaponFireModesComponent>(turret).CurrentFireMode, Is.EqualTo(1));
        });
        await server.WaitPost(() =>
        {
            if (ending == "dead")
                server.System<MobStateSystem>().ChangeMobState(brain, MobState.Dead);
            else if (ending == "destroyed")
                em.DeleteEntity(core);
            else
            {
                var containers = server.System<SharedContainerSystem>();
                containers.Remove(brain, containers.GetContainer(core, StationAiCoreComponent.Container), force: true);
                var card = em.SpawnEntity("Intellicard", map.GridCoords);
                containers.Insert(brain, containers.GetContainer(card, StationAiHolderComponent.Container));
            }
        });
        await pair.RunSeconds(1);
        await server.WaitAssertion(() =>
        {
            Assert.That(em.GetComponent<DeployableTurretComponent>(turret).Enabled, Is.EqualTo(previouslyEnabled));
            Assert.That(em.GetComponent<BatteryWeaponFireModesComponent>(turret).CurrentFireMode, Is.Zero);
            var settings = em.GetComponent<TurretTargetSettingsComponent>(turret);
            Assert.That(server.System<TurretTargetSettingsSystem>().EntityIsTargetForTurret((turret, settings), cultist), Is.True);
            var network = em.GetComponent<DeviceNetworkComponent>(turret);
            var command = new DeviceNetworkPacketEvent<TurretControllerSetArmamentPayload>(
                0, null, 0, "test", (turret, network), new TurretControllerSetArmamentPayload { ArmamentState = 1 });
            em.EventBus.RaiseLocalEvent(turret, ref command);
            Assert.That(em.GetComponent<DeployableTurretComponent>(turret).Enabled, Is.True);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task MultipleCultAiCoresKeepControlWithinTheirMap()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        var otherMap = await pair.CreateTestMap();
        await server.WaitAssertion(() =>
        {
            var user = em.SpawnEntity("MobHuman", map.GridCoords);
            em.EnsureComponent<ClockworkCultistComponent>(user);
            var containers = server.System<SharedContainerSystem>();
            var cores = new EntityUid[2];
            var brains = new EntityUid[2];
            for (var i = 0; i < cores.Length; i++)
            {
                cores[i] = em.SpawnEntity("PlayerStationAiEmpty", map.GridCoords);
                brains[i] = em.SpawnEntity("StationAiBrain", map.GridCoords);
                em.RemoveComponent<InputMoverComponent>(brains[i]);
                containers.Insert(brains[i], containers.GetContainer(cores[i], StationAiCoreComponent.Container));
                em.EventBus.RaiseEvent(EventSource.Local, new ConvertSiliconToClockworkEvent(cores[i], user));
            }
            var turret = em.SpawnEntity("WeaponEnergyTurretAI", map.GridCoords);
            var otherTurret = em.SpawnEntity("WeaponEnergyTurretAI", otherMap.GridCoords);
            var defense = server.System<TurretControlSystem>();
            defense.RefreshControl();
            Assert.That(em.HasComponent<TurretControlComponent>(turret), Is.True);
            Assert.That(em.HasComponent<TurretControlComponent>(otherTurret), Is.False);
            containers.Remove(brains[0], containers.GetContainer(cores[0], StationAiCoreComponent.Container), force: true);
            defense.RefreshControl();
            Assert.That(em.HasComponent<TurretControlComponent>(turret), Is.True);
            em.DeleteEntity(cores[1]);
            defense.RefreshControl();
            Assert.That(em.HasComponent<TurretControlComponent>(turret), Is.False);
        });
        await pair.CleanReturnAsync();
    }
}
