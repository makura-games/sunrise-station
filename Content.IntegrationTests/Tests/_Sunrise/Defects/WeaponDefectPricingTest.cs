using Content.Server.Cargo.Systems;
using Content.Shared.Cargo;
using Content.Shared.Defects.Components;
using Content.Shared.Weapons.Ranged.Components;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using System.Linq;

namespace Content.IntegrationTests.Tests._Sunrise.Defects;

[TestFixture]
public sealed class WeaponDefectPricingTest
{
    [Test]
    public async Task GreytideCratesCannotBeResoldForMoreThanTheirCost()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entities = server.EntMan;
        var pricing = server.System<PricingSystem>();

        await server.WaitAssertion(() =>
        {
            var crates = new (string Id, int Cost, string[] Weapons)[]
            {
                ("CrateGreytideMakeshiftWeapons", 2750,
                    ["WeaponPistolMakeshiftCrafted", "WeaponRevolverMakeshift", "WeaponShotgunImprovisedLoaded", "WeaponSubMachineGunMakeshift", "WeaponSniperMakeshift"]),
                ("CrateGreytideImprovisedWeapons", 1750,
                    ["WeaponPistolImprovised", "WeaponRevolverImprovised", "WeaponShotgunImprovised", "WeaponSubMachineGunImprovised", "WeaponSniperImprovised", "WeaponGrenadeLauncherImprovised"]),
                ("CrateGreytideForgedWeapons", 3000,
                    ["WeaponPistolForged", "WeaponRevolverForged", "WeaponShotgunForged", "WeaponSubMachineGunForged", "WeaponSniperForged"]),
            };

            foreach (var (id, cost, weapons) in crates)
            {
                var crate = entities.SpawnEntity(id, map.GridCoords);
                var maximumWeaponPrice = 0d;
                var mostExpensiveWeapon = string.Empty;
                var contents = string.Empty;
                foreach (var weaponId in weapons)
                {
                    var weapon = entities.SpawnEntity(weaponId, map.GridCoords);
                    var defects = entities.GetComponents(weapon).OfType<DefectComponent>()
                        .Select(component => component.GetType()).ToArray();
                    foreach (var defect in defects)
                        entities.RemoveComponent(weapon, defect);
                    var weaponPrice = pricing.GetPrice(weapon);
                    if (weaponPrice > maximumWeaponPrice)
                    {
                        maximumWeaponPrice = weaponPrice;
                        mostExpensiveWeapon = weaponId;
                        if (entities.TryGetComponent<ContainerManagerComponent>(weapon, out var containers))
                            contents = string.Join(", ", containers.Containers.Values.SelectMany(container => container.ContainedEntities)
                                .Select(item => $"{entities.GetComponent<MetaDataComponent>(item).EntityPrototype?.ID}={pricing.GetPrice(item)}"));
                    }
                }

                Assert.That(pricing.GetPrice(crate, includeContents: false) + 5 * maximumWeaponPrice,
                    Is.AtMost(cost), $"{id}: {mostExpensiveWeapon} = {maximumWeaponPrice}; {contents}");
            }
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ImprovisedWeaponsUseTheirSharedPriceLimits()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entities = server.EntMan;
        var pricing = server.System<PricingSystem>();

        await server.WaitAssertion(() =>
        {
            var weapons = new (string Id, double Limit)[]
            {
                ("WeaponPistolMakeshiftCrafted", 25),
                ("WeaponRevolverMakeshift", 25),
                ("WeaponSubMachineGunMakeshift", 25),
                ("WeaponSniperMakeshift", 25),
                ("WeaponMakeshiftLaser", 25),
                ("WeaponPistolImprovised", 80),
                ("WeaponPistolForged", 80),
                ("WeaponRevolverImprovised", 80),
                ("WeaponRevolverForged", 80),
                ("WeaponSubMachineGunImprovised", 80),
                ("WeaponSubMachineGunForged", 80),
                ("WeaponSniperImprovised", 80),
                ("WeaponSniperForged", 80),
                ("WeaponShotgunImprovised", 80),
                ("WeaponShotgunForged", 80),
                ("WeaponGrenadeLauncherImprovised", 80),
                ("WeaponImprovisedPneumaticCannon", 80),
            };

            foreach (var (id, limit) in weapons)
            {
                var weapon = entities.SpawnEntity(id, map.GridCoords);
                var additionalPrice = new PriceCalculationEvent();
                entities.EventBus.RaiseLocalEvent(weapon, ref additionalPrice);
                Assert.That(pricing.GetPrice(weapon, includeContents: false), Is.AtMost(limit + additionalPrice.Price), id);
            }
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task MoreDefectsReduceWeaponPriceWithoutDiscountingContents()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entities = server.EntMan;
        var pricing = server.System<PricingSystem>();

        await server.WaitAssertion(() =>
        {
            var gun = entities.SpawnEntity("WeaponSubMachineGunC20r", map.GridCoords);
            var basePrice = pricing.GetPrice(gun, includeContents: false);
            var contentsPrice = pricing.GetPrice(gun) - basePrice;
            Assert.That(basePrice, Is.Positive);
            Assert.That(contentsPrice, Is.Positive);

            entities.AddComponent<GunJamDefectComponent>(gun);
            Assert.That(pricing.GetPrice(gun, includeContents: false), Is.EqualTo(basePrice * 0.85).Within(0.01));
            Assert.That(pricing.GetPrice(gun), Is.EqualTo(basePrice * 0.85 + contentsPrice).Within(0.01));

            entities.AddComponent<WeakRecoilSpringDefectComponent>(gun);
            Assert.That(pricing.GetPrice(gun, includeContents: false), Is.EqualTo(basePrice * 0.7).Within(0.01));

            entities.RemoveComponent<GunJamDefectComponent>(gun);
            Assert.That(pricing.GetPrice(gun, includeContents: false), Is.EqualTo(basePrice * 0.85).Within(0.01));

            entities.AddComponent<GunJamDefectComponent>(gun);
            entities.AddComponent<SimpleDefectComponent>(gun);
            entities.AddComponent<BentSwitchDefectComponent>(gun);
            entities.AddComponent<StaticShockDefectComponent>(gun);
            entities.AddComponent<RandomFuseDefectComponent>(gun);
            Assert.That(pricing.GetPrice(gun, includeContents: false), Is.EqualTo(basePrice * 0.25).Within(0.01));

            var wrench = entities.SpawnEntity("Wrench", map.GridCoords);
            var wrenchPrice = pricing.GetPrice(wrench);
            entities.AddComponent<SimpleDefectComponent>(wrench);
            Assert.That(pricing.GetPrice(wrench), Is.EqualTo(wrenchPrice));
        });

        await pair.CleanReturnAsync();
    }
}
