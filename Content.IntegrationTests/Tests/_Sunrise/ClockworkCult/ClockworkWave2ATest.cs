using Content.Shared._Sunrise.ClockworkCult.ItemEnchant;
using Content.Server._Sunrise.ClockworkCult;
using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared._Sunrise.ItemEnchant;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Whitelist;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._Sunrise.ClockworkCult;

[TestFixture]
public sealed class ClockworkWave2ATest
{
    [Test]
    public async Task MidasRejectsDistantSteel()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        await server.WaitAssertion(() =>
        {
            var em = server.EntMan;
            var user = em.SpawnEntity("MobHuman", map.GridCoords);
            Assert.That(server.System<ClockworkCultistSystem>().TryConvertCultist(user, giveConversionItem: false), Is.True);
            var aura = em.SpawnEntity("SunriseTouchSpellMidas", map.GridCoords);
            Assert.That(server.System<SharedHandsSystem>().TryPickupAnyHand(user, aura), Is.True);
            var steel = em.SpawnEntity("SheetSteel", new EntityCoordinates(map.Grid, 20, 20));
            Assert.That(server.System<ClockworkItemEnchantSystem>().TryApplyMidasTouch(
                (aura, em.GetComponent<SunriseTouchSpellMidasComponent>(aura)), steel, user), Is.False);
            Assert.That(em.EntityExists(steel), Is.True);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task NeutralItemDoesNotRequireCultMembershipOrPower()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        await server.WaitAssertion(() =>
        {
            var em = server.EntMan;
            var user = em.SpawnEntity("MobHuman", map.GridCoords);
            var item = em.SpawnEntity("Crowbar", map.GridCoords);
            var enchantable = em.AddComponent<EnchantableItemComponent>(item);
            Assert.That(enchantable.Faction.HasValue, Is.False);
            Assert.That(server.System<SharedHandsSystem>().TryPickupAnyHand(user, item), Is.True);
            Assert.That(server.System<ItemEnchantSystem>().TryApplyEnchant(
                (item, enchantable), "ClockworkEnchantSlabStun", user), Is.True);
            var appearance = server.System<SharedAppearanceSystem>();
            Assert.That(appearance.TryGetData<Robust.Shared.Utility.ResPath>(
                item, ItemEnchantVisuals.OverlayRsi, out _), Is.True);
            Assert.That(appearance.TryGetData<string>(
                item, ItemEnchantVisuals.OverlayState, out var state), Is.True);
            Assert.That(state, Is.EqualTo("clock_slab_overlay_1"));
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task EnchanterRechecksWhitelistAfterChanneling()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        EntityUid item = default;
        await server.WaitAssertion(() =>
        {
            var em = server.EntMan;
            var user = em.SpawnEntity("MobHuman", map.GridCoords);
            item = em.SpawnEntity("Crowbar", map.GridCoords);
            var enchantable = em.AddComponent<EnchantableItemComponent>(item);
            var tool = em.SpawnEntity("Crowbar", map.GridCoords);
            var enchanter = em.AddComponent<ItemEnchanterComponent>(tool);
            enchanter.Enchant = "ClockworkEnchantSlabStun";
            enchanter.DoAfterDelay = TimeSpan.FromSeconds(0.2);
            var hands = server.System<SharedHandsSystem>();
            Assert.That(hands.TryPickupAnyHand(user, item), Is.True);
            Assert.That(hands.TryPickupAnyHand(user, tool), Is.True);
            Assert.That(server.System<ItemEnchantSystem>().TryStartEnchanting(
                (tool, enchanter), (item, enchantable), user), Is.True);
            enchanter.Whitelist = new EntityWhitelist { Components = new[] { "ClockworkCultist" } };
        });
        await pair.RunSeconds(0.5f);
        await server.WaitAssertion(() =>
            Assert.That(server.EntMan.HasComponent<ActiveItemEnchantComponent>(item), Is.False));
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task CultEnchantRechecksMembershipAfterChanneling()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        EntityUid slab = default;
        await server.WaitAssertion(() =>
        {
            var em = server.EntMan;
            var user = em.SpawnEntity("MobHuman", map.GridCoords);
            Assert.That(server.System<ClockworkCultistSystem>().TryConvertCultist(user, giveConversionItem: false), Is.True);
            slab = em.SpawnEntity("SunriseClockworkSlab", map.GridCoords);
            Assert.That(server.System<SharedHandsSystem>().TryPickupAnyHand(user, slab), Is.True);
            server.System<ClockworkItemEnchantSystem>().StartEnchantingItem(
                user, (slab, em.GetComponent<EnchantableItemComponent>(slab)), "ClockworkEnchantSlabStun");
            em.RemoveComponent<ClockworkCultistComponent>(user);
        });
        await pair.RunSeconds(4.5f);
        await server.WaitAssertion(() =>
            Assert.That(server.EntMan.HasComponent<ActiveItemEnchantComponent>(slab), Is.False));
        await pair.CleanReturnAsync();
    }
}
