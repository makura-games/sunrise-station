using System.Collections.Generic;
using System.Linq;
using Content.Server._Sunrise.ClockworkCult;
using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared._Sunrise.ClockworkCult.ItemEnchant;
using Content.Shared._Sunrise.ItemEnchant;
using Content.Shared._Sunrise.RadialSelector;
using Content.Shared.Hands.EntitySystems;
using Robust.Shared.GameObjects;
using ServerUserInterfaceSystem = Robust.Server.GameObjects.UserInterfaceSystem;

namespace Content.IntegrationTests.Tests._Sunrise.ClockworkCult;

[TestFixture]
public sealed class ClockworkEnchantMenuBoundaryTest
{
    [Test]
    public async Task SharedSourceKeepsEnchantEntriesForBothActors()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var ui = server.System<ServerUserInterfaceSystem>();
        var enchant = server.System<ClockworkItemEnchantSystem>();
        var cultists = server.System<ClockworkCultistSystem>();
        var hands = server.System<SharedHandsSystem>();
        var map = await pair.CreateTestMap();
        EntityUid source = default;
        EntityUid firstActor = default;
        EntityUid secondActor = default;
        EntityUid slab = default;
        EntityUid shard = default;
        var prepared = false;

        await server.WaitPost(() =>
        {
            source = entMan.SpawnEntity("SunriseClockworkSlab", map.GridCoords);
            firstActor = entMan.SpawnEntity("MobHuman", map.GridCoords);
            secondActor = entMan.SpawnEntity("MobHuman", map.GridCoords);
            slab = entMan.SpawnEntity("SunriseClockworkSlab", map.GridCoords);
            shard = entMan.SpawnEntity("SunriseStrangeShard", map.GridCoords);
            prepared = cultists.TryConvertCultist(firstActor, giveConversionItem: false)
                && cultists.TryConvertCultist(secondActor, giveConversionItem: false)
                && hands.TryPickupAnyHand(firstActor, slab)
                && hands.TryPickupAnyHand(secondActor, shard);
        });

        await server.WaitAssertion(() => Assert.That(prepared, Is.True));
        await server.WaitPost(() =>
        {
            enchant.OpenEnchantSelectionMenu(source, (slab, entMan.GetComponent<EnchantableItemComponent>(slab)), firstActor);
            enchant.OpenEnchantSelectionMenu(source, (shard, entMan.GetComponent<EnchantableItemComponent>(shard)), secondActor);
            // Повторное обновление первого пользователя должно сохранить записи второго.
            enchant.OpenEnchantSelectionMenu(source, (slab, entMan.GetComponent<EnchantableItemComponent>(slab)), firstActor);
        });

        await server.WaitAssertion(() =>
        {
            Assert.That(ui.IsUiOpen(source, RadialSelectorUiKey.Key, firstActor), Is.True);
            Assert.That(ui.IsUiOpen(source, RadialSelectorUiKey.Key, secondActor), Is.True);
            Assert.That(ui.TryGetUiState<RadialSelectorBuiState>(source, RadialSelectorUiKey.Key, out var state), Is.True);
            var firstEntries = state!.PersonalEntries[entMan.GetNetEntity(firstActor)];
            var secondEntries = state.PersonalEntries[entMan.GetNetEntity(secondActor)];
            var expectedSlabEntries = entMan.GetComponent<EnchantableItemComponent>(slab).AllowedEnchants!
                .Where(id => id.Id != "SunriseClockworkEnchantSlabRitualGuidance")
                .Select(id => $"enchant|{entMan.GetNetEntity(slab)}|{id.Id}");
            var expectedShardEntries = entMan.GetComponent<EnchantableItemComponent>(shard).AllowedEnchants!
                .Select(id => $"enchant|{entMan.GetNetEntity(shard)}|{id.Id}");
            Assert.That(firstEntries.Select(entry => entry.Id), Is.EquivalentTo(expectedSlabEntries));
            Assert.That(secondEntries.Select(entry => entry.Id), Is.EquivalentTo(expectedShardEntries));
            Assert.That(firstEntries, Is.Not.Empty);
            Assert.That(secondEntries, Is.Not.Empty);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task NonCultistSelectionDoesNotCloseUnrelatedRadialSelector()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var ui = server.System<ServerUserInterfaceSystem>();
        var selector = server.System<RadialSelectorSystem>();
        var map = await pair.CreateTestMap();
        EntityUid actor = default;
        EntityUid source = default;

        await server.WaitPost(() =>
        {
            actor = entMan.SpawnEntity("MobHuman", map.GridCoords);
            source = entMan.SpawnEntity("Crowbar", map.GridCoords);
            entMan.EnsureComponent<RadialSelectorComponent>(source);
            ui.SetUi(source, RadialSelectorUiKey.Key, new InterfaceData("RadialSelectorBoundUserInterface"));
            // Даже совпадающий с культовым ID не даёт адаптеру владение чужой сессией.
            selector.SetPersonalEntries(source, actor,
                new List<RadialSelectorEntry> { new("midas_touch", "Foreign selection") });
            ui.OpenUi(source, RadialSelectorUiKey.Key, actor);
        });

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<ClockworkCultistComponent>(actor), Is.False);
            Assert.That(ui.IsUiOpen(source, RadialSelectorUiKey.Key, actor), Is.True);
        });

        await server.WaitPost(() =>
        {
            var message = new RadialSelectorSelectedMessage("midas_touch")
            {
                Actor = actor,
                UiKey = RadialSelectorUiKey.Key,
            };
            entMan.EventBus.RaiseLocalEvent(source, message);
        });

        await server.WaitAssertion(() =>
        {
            Assert.That(ui.IsUiOpen(source, RadialSelectorUiKey.Key, actor), Is.True);
            Assert.That(ui.TryGetUiState<RadialSelectorBuiState>(source, RadialSelectorUiKey.Key, out var state), Is.True);
            Assert.That(state!.PersonalEntries[entMan.GetNetEntity(actor)].Single().Id, Is.EqualTo("midas_touch"));
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task DroppingItemClosesOnlyMatchingItemAndActorMenus()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var ui = server.System<ServerUserInterfaceSystem>();
        var enchant = server.System<ClockworkItemEnchantSystem>();
        var cultists = server.System<ClockworkCultistSystem>();
        var hands = server.System<SharedHandsSystem>();
        var map = await pair.CreateTestMap();
        EntityUid sharedSource = default;
        EntityUid otherSource = default;
        EntityUid firstActor = default;
        EntityUid secondActor = default;
        EntityUid droppedItem = default;
        EntityUid otherItem = default;
        EntityUid secondActorItem = default;
        var prepared = false;
        var dropped = false;

        await server.WaitPost(() =>
        {
            sharedSource = entMan.SpawnEntity("SunriseClockworkSlab", map.GridCoords);
            otherSource = entMan.SpawnEntity("SunriseClockworkSlab", map.GridCoords);
            firstActor = entMan.SpawnEntity("MobHuman", map.GridCoords);
            secondActor = entMan.SpawnEntity("MobHuman", map.GridCoords);
            droppedItem = entMan.SpawnEntity("SunriseClockworkSlab", map.GridCoords);
            otherItem = entMan.SpawnEntity("SunriseStrangeShard", map.GridCoords);
            secondActorItem = entMan.SpawnEntity("SunriseStrangeShard", map.GridCoords);
            prepared = cultists.TryConvertCultist(firstActor, giveConversionItem: false)
                && cultists.TryConvertCultist(secondActor, giveConversionItem: false)
                && hands.TryPickupAnyHand(firstActor, droppedItem)
                && hands.TryPickupAnyHand(firstActor, otherItem)
                && hands.TryPickupAnyHand(secondActor, secondActorItem);
        });

        await server.WaitAssertion(() => Assert.That(prepared, Is.True));
        await server.WaitPost(() =>
        {
            enchant.OpenEnchantSelectionMenu(sharedSource,
                (droppedItem, entMan.GetComponent<EnchantableItemComponent>(droppedItem)), firstActor);
            enchant.OpenEnchantSelectionMenu(sharedSource,
                (secondActorItem, entMan.GetComponent<EnchantableItemComponent>(secondActorItem)), secondActor);
            enchant.OpenEnchantSelectionMenu(otherSource,
                (otherItem, entMan.GetComponent<EnchantableItemComponent>(otherItem)), firstActor);
        });

        await server.WaitAssertion(() =>
        {
            Assert.That(ui.IsUiOpen(sharedSource, RadialSelectorUiKey.Key, firstActor), Is.True);
            Assert.That(ui.IsUiOpen(sharedSource, RadialSelectorUiKey.Key, secondActor), Is.True);
            Assert.That(ui.IsUiOpen(otherSource, RadialSelectorUiKey.Key, firstActor), Is.True);
        });

        await server.WaitPost(() => dropped = hands.TryDrop(firstActor, droppedItem));
        await server.WaitAssertion(() =>
        {
            Assert.That(dropped, Is.True);
            Assert.That(ui.IsUiOpen(sharedSource, RadialSelectorUiKey.Key, firstActor), Is.False);
            Assert.That(ui.IsUiOpen(sharedSource, RadialSelectorUiKey.Key, secondActor), Is.True);
            Assert.That(ui.IsUiOpen(otherSource, RadialSelectorUiKey.Key, firstActor), Is.True);
        });

        await pair.CleanReturnAsync();
    }
}
