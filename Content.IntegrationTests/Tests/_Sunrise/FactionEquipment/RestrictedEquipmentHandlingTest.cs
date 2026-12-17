using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared._Sunrise.FactionEquipment.Components;
using Content.Shared._Sunrise.FactionEquipment.Systems;
using Content.Shared.Bible.Components;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Movement.Pulling.Systems;
using Content.Shared.Storage.EntitySystems;
using Content.Shared.Weapons.Misc;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._Sunrise.FactionEquipment;

[TestFixture]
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

    private static (EntityUid Allowed, EntityUid Outsider) SpawnUsers(IEntityManager em, EntityCoordinates coords)
    {
        var allowed = em.SpawnEntity("MobHuman", coords);
        em.EnsureComponent<BibleUserComponent>(allowed);
        var outsider = em.SpawnEntity("MobHuman", coords);
        return (allowed, outsider);
    }

    [TestCase("SunriseTestRestrictedHandling", false)]
    [TestCase("SunriseTestRestrictedUseOnly", true)]
    public async Task MovementRestrictionsAreOptIn(string prototype, bool outsiderAllowed)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var pulling = server.System<PullingSystem>();
        var tether = server.System<SharedTetherGunSystem>();
        var map = await pair.CreateTestMap();
        EntityUid allowed = default, outsider = default, item = default, gun = default, target = default;
        bool outsiderPull = false, allowedPull = false, outsiderTether = false, allowedTether = true;

        await server.WaitPost(() =>
        {
            (allowed, outsider) = SpawnUsers(em, map.GridCoords);
            item = em.SpawnEntity(prototype, map.GridCoords);
        });

        await server.WaitAssertion(() =>
        {
            Assert.That(em.HasComponent<ClockworkPartComponent>(item), Is.False);
            Assert.That(em.HasComponent<ClockworkCultistComponent>(allowed), Is.False);
        });

        await server.WaitPost(() =>
        {
            outsiderPull = pulling.TryStartPull(outsider, item);
            if (outsiderPull)
                pulling.TryStopPull(item, em.GetComponent<PullableComponent>(item), outsider);
            allowedPull = pulling.TryStartPull(allowed, item);
            if (allowedPull)
                pulling.TryStopPull(item, em.GetComponent<PullableComponent>(item), allowed);

            gun = em.SpawnEntity("WeaponForceGun", map.GridCoords);
            target = em.SpawnEntity(prototype, map.GridCoords);
            outsiderTether = tether.TryTether(gun, target, outsider);
            if (!outsiderAllowed)
                allowedTether = tether.TryTether(gun, target, allowed);
        });

        await server.WaitAssertion(() =>
        {
            Assert.That(outsiderPull, Is.EqualTo(outsiderAllowed));
            Assert.That(allowedPull, Is.True);
            Assert.That(outsiderTether, Is.EqualTo(outsiderAllowed));
            if (!outsiderAllowed)
                Assert.That(allowedTether, Is.True);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task PullValidationIsPureAndPenaltyHasCooldown()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var system = server.System<FactionEquipmentSystem>();
        var damage = server.System<DamageableSystem>();
        var map = await pair.CreateTestMap();
        EntityUid user = default, item = default;
        RestrictedFactionEquipmentComponent component = default!;
        DamageableComponent damageable = default!;
        var before = 0f;
        var afterPure = 0f;
        var afterFirst = 0f;
        var afterSecond = 0f;
        bool canPull = true, firstPull = true, secondPull = true;

        await server.WaitPost(() =>
        {
            user = em.SpawnEntity("MobHuman", map.GridCoords);
            item = em.SpawnEntity("SunriseTestRestrictedHandling", map.GridCoords);
            component = em.GetComponent<RestrictedFactionEquipmentComponent>(item);
            damageable = em.GetComponent<DamageableComponent>(user);
            before = damage.GetPositiveDamage((user, damageable)).GetTotal().Float();
            canPull = system.CanPullEquipment((item, component), user, quiet: true);
            afterPure = damage.GetPositiveDamage((user, damageable)).GetTotal().Float();

            firstPull = system.TryPullEquipment((item, component), user);
            afterFirst = damage.GetPositiveDamage((user, damageable)).GetTotal().Float();

            secondPull = system.TryPullEquipment((item, component), user);
            afterSecond = damage.GetPositiveDamage((user, damageable)).GetTotal().Float();
        });

        await server.WaitAssertion(() =>
        {
            Assert.That(canPull, Is.False);
            Assert.That(afterPure, Is.EqualTo(before));
            Assert.That(firstPull, Is.False);
            Assert.That(afterFirst, Is.GreaterThan(before));
            Assert.That(secondPull, Is.False);
            Assert.That(afterSecond, Is.EqualTo(afterFirst));
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ContainersUseWhitelistAndActualClosingUser()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var containers = server.System<SharedContainerSystem>();
        var hands = server.System<SharedHandsSystem>();
        var entityStorage = server.System<SharedEntityStorageSystem>();
        var map = await pair.CreateTestMap();
        EntityUid item = default;
        BaseContainer contents = default!;
        bool insertedUnheld = true, insertedHeld = false, insertedDisallowedSlot = true, insertedUnrestricted = false;
        bool outsiderOpened = false, outsiderClosed = false, containedAfterOutsider = true;
        bool allowedOpened = false, allowedClosed = false, containedAfterAllowed = false;

        await server.WaitPost(() =>
        {
            var (allowed, outsider) = SpawnUsers(em, map.GridCoords);
            item = em.SpawnEntity("SunriseTestRestrictedHandling", map.GridCoords);
            var bag = em.SpawnEntity("ClothingBackpack", map.GridCoords);
            var storage = containers.EnsureContainer<Container>(bag, "restricted-test");
            insertedUnheld = containers.Insert(item, storage);

            if (hands.TryPickupAnyHand(allowed, bag))
                insertedHeld = containers.Insert(item, storage);
            containers.Remove(item, storage, force: true);

            var machine = em.SpawnEntity(null, map.GridCoords);
            var slot = containers.EnsureContainer<Container>(machine, "restricted-test");
            insertedDisallowedSlot = containers.Insert(item, slot);
            var unrestricted = em.SpawnEntity("SunriseTestRestrictedUseOnly", map.GridCoords);
            insertedUnrestricted = containers.Insert(unrestricted, slot);

            var crate = em.SpawnEntity("CrateGenericSteel", map.GridCoords);
            contents = containers.GetContainer(crate, SharedEntityStorageSystem.ContainerName);
            outsiderOpened = entityStorage.TryOpenStorage(outsider, crate);
            outsiderClosed = entityStorage.TryCloseStorage(crate, outsider);
            containedAfterOutsider = contents.Contains(item);

            allowedOpened = entityStorage.TryOpenStorage(allowed, crate);
            allowedClosed = entityStorage.TryCloseStorage(crate, allowed);
            containedAfterAllowed = contents.Contains(item);
        });

        await server.WaitAssertion(() =>
        {
            Assert.That(insertedUnheld, Is.False);
            Assert.That(insertedHeld, Is.True);
            Assert.That(insertedDisallowedSlot, Is.False);
            Assert.That(insertedUnrestricted, Is.True);
            Assert.That(outsiderOpened, Is.True);
            Assert.That(outsiderClosed, Is.True);
            Assert.That(containedAfterOutsider, Is.False);
            Assert.That(allowedOpened, Is.True);
            Assert.That(allowedClosed, Is.True);
            Assert.That(containedAfterAllowed, Is.True);
        });

        await pair.CleanReturnAsync();
    }
}
