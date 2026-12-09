using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared._Sunrise.FactionEquipment.Components;
using Content.Shared._Sunrise.FactionEquipment.Systems;
using Content.Shared.Bible.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Movement.Pulling.Systems;
using Content.Shared.Storage.EntitySystems;
using Content.Shared.Weapons.Misc;
using Robust.Shared.Containers;

namespace Content.IntegrationTests.Tests._Sunrise.FactionEquipment;

[TestFixture]
[NonParallelizable]
public sealed class RestrictedEquipmentHandlingTest
{
    [TestPrototypes]
    private const string Prototypes = """
        - type: entity
          id: SunriseTestRestrictedHandling
          parent: SheetSteel1
          components:
          - type: RestrictedFactionEquipment
            allowedUsers:
              components: [BibleUser]
            restrictPulling: true
            restrictTethering: true
            restrictContainers: true
            allowedContainers:
              components: [Hands, Storage, EntityStorage]
            penaltyDamage:
              types:
                Heat: 5

        - type: entity
          id: SunriseTestRestrictedUseOnly
          parent: SheetSteel1
          components:
          - type: RestrictedFactionEquipment
            allowedUsers:
              components: [BibleUser]
        """;

    [TestCase("SunriseTestRestrictedHandling", false)]
    [TestCase("SunriseTestRestrictedUseOnly", true)]
    public async Task MovementRestrictionsAreOptIn(string prototype, bool outsiderAllowed)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        await server.WaitAssertion(() =>
        {
            var allowed = em.SpawnEntity("MobHuman", map.GridCoords);
            em.EnsureComponent<BibleUserComponent>(allowed);
            var outsider = em.SpawnEntity("MobHuman", map.GridCoords);
            var item = em.SpawnEntity(prototype, map.GridCoords);
            Assert.That(em.HasComponent<ClockworkPartComponent>(item), Is.False);
            Assert.That(em.HasComponent<ClockworkCultistComponent>(allowed), Is.False);
            var pulling = server.System<PullingSystem>();
            Assert.That(pulling.TryStartPull(outsider, item), Is.EqualTo(outsiderAllowed));
            if (outsiderAllowed)
                pulling.TryStopPull(item, em.GetComponent<PullableComponent>(item), outsider);
            Assert.That(pulling.TryStartPull(allowed, item), Is.True);
            pulling.TryStopPull(item, em.GetComponent<PullableComponent>(item), allowed);

            var gun = em.SpawnEntity("WeaponForceGun", map.GridCoords);
            var target = em.SpawnEntity(prototype, map.GridCoords);
            var tether = server.System<SharedTetherGunSystem>();
            Assert.That(tether.TryTether(gun, target, outsider), Is.EqualTo(outsiderAllowed));
            if (!outsiderAllowed)
                Assert.That(tether.TryTether(gun, target, allowed), Is.True);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task PullValidationIsPureAndPenaltyHasCooldown()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        await server.WaitAssertion(() =>
        {
            var user = em.SpawnEntity("MobHuman", map.GridCoords);
            var item = em.SpawnEntity("SunriseTestRestrictedHandling", map.GridCoords);
            var component = em.GetComponent<RestrictedFactionEquipmentComponent>(item);
            var system = server.System<FactionEquipmentSystem>();
            var damage = server.System<DamageableSystem>();
            var before = damage.GetAllDamage(user).GetTotal();
            Assert.That(system.CanPullEquipment((item, component), user, quiet: true), Is.False);
            Assert.That(damage.GetAllDamage(user).GetTotal(), Is.EqualTo(before));
            Assert.That(system.TryPullEquipment((item, component), user), Is.False);
            var after = damage.GetAllDamage(user).GetTotal();
            Assert.That(after, Is.GreaterThan(before));
            Assert.That(system.TryPullEquipment((item, component), user), Is.False);
            Assert.That(damage.GetAllDamage(user).GetTotal(), Is.EqualTo(after));
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ContainersUseWhitelistAndActualClosingUser()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        await server.WaitAssertion(() =>
        {
            var allowed = em.SpawnEntity("MobHuman", map.GridCoords);
            em.EnsureComponent<BibleUserComponent>(allowed);
            var outsider = em.SpawnEntity("MobHuman", map.GridCoords);
            var item = em.SpawnEntity("SunriseTestRestrictedHandling", map.GridCoords);
            var bag = em.SpawnEntity("ClothingBackpack", map.GridCoords);
            var containers = server.System<SharedContainerSystem>();
            var storage = containers.EnsureContainer<Container>(bag, "restricted-test");
            Assert.That(containers.Insert(item, storage), Is.False);
            var hands = server.System<SharedHandsSystem>();
            Assert.That(hands.TryPickupAnyHand(allowed, bag), Is.True);
            Assert.That(containers.Insert(item, storage), Is.True);
            containers.Remove(item, storage, force: true);

            var machine = em.SpawnEntity(null, map.GridCoords);
            var slot = containers.EnsureContainer<Container>(machine, "restricted-test");
            Assert.That(containers.Insert(item, slot), Is.False);
            var unrestricted = em.SpawnEntity("SunriseTestRestrictedUseOnly", map.GridCoords);
            Assert.That(containers.Insert(unrestricted, slot), Is.True);

            var crate = em.SpawnEntity("CrateGenericSteel", map.GridCoords);
            var entityStorage = server.System<SharedEntityStorageSystem>();
            var contents = containers.GetContainer(crate, SharedEntityStorageSystem.ContainerName);
            Assert.That(entityStorage.TryOpenStorage(outsider, crate), Is.True);
            Assert.That(entityStorage.TryCloseStorage(crate, outsider), Is.True);
            Assert.That(contents.Contains(item), Is.False);
            Assert.That(entityStorage.TryOpenStorage(allowed, crate), Is.True);
            Assert.That(entityStorage.TryCloseStorage(crate, allowed), Is.True);
            Assert.That(contents.Contains(item), Is.True);
        });
        await pair.CleanReturnAsync();
    }
}
