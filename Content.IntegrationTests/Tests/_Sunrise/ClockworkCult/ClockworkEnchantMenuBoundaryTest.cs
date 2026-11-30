using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Reflection;
using Content.Client._Sunrise.RadialSelector;
using Content.Client._Sunrise.UserInterface.Radial;
using Content.Server._Sunrise.ClockworkCult;
using Content.Server._Sunrise.ClockworkCult.GameRule;
using Content.Server.GameTicking;
using Content.Server.Station.Systems;
using Content.Shared._Sunrise.ClockworkCult;
using Content.Shared._Sunrise.RadialConstruction;
using Content.Shared.Maps;
using Content.Shared.Station.Components;
using Content.Shared.Examine;
using Robust.Client.UserInterface;
using Robust.Shared.Utility;
using Robust.Shared.Prototypes;
using Robust.Shared.Map;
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
    [TestPrototypes]
    private const string PolicyPrototypes = """
- type: itemEnchant
  id: SunriseTestAlternateGuidance
  name: clockwork-enchant-slab-ritual-guidance
  description: clockwork-enchant-slab-ritual-guidance-desc
  powerCost: 0
  charges: 1
  components:
  - type: ClockworkSlabRitualGuidanceEnchant

- type: itemEnchant
  id: SunriseTestRangeEnchant
  name: clockwork-enchant-slab-ritual-guidance
  powerCost: 0
  charges: 1

- type: itemEnchant
  id: SunriseTestMissingEnchantTranslation
  name: sunrise-test-missing-enchant-translation
  powerCost: 0
  charges: 1

- type: entity
  id: SunriseTestNamedRadialParent
  parent: Crowbar
  name: inherited radial choice
  abstract: true

- type: entity
  id: SunriseTestNamedRadialChild
  parent: SunriseTestNamedRadialParent

- type: radialStructureRecipe
  id: SunriseTestAlternateAreaRecipe
  category: ClockworkTest
  name: clockwork-structure-cogscarab-fabricator
  resultConstruction: TableBrass
  requiresFreeClockworkArea: true
  icon:
    sprite: _Sunrise/ClockworkCult/Structures/structures.rsi
    state: fabricator

- type: radialStructureRecipe
  id: SunriseTestAlternateBuilderRecipe
  category: ClockworkTest
  name: clockwork-structure-cogscarab-fabricator
  resultConstruction: TableBrass
  blockCogscarabBuilder: true
  icon:
    sprite: _Sunrise/ClockworkCult/Structures/structures.rsi
    state: fabricator
""";

    [TestCase(1.25f, 1.24f, true)]
    [TestCase(1.25f, 1.25f, true)]
    [TestCase(1.25f, 1.26f, false)]
    [TestCase(0f, 0f, true)]
    public async Task ConfiguredHeartEnchantRangeControlsMenuAndApplication(float range, float distance, bool accessible)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid user = default, heart = default, source = default;
        await server.WaitPost(() =>
        {
            ClockworkTestSetup.EnsureFloor(server.System<SharedMapSystem>(),
                server.ResolveDependency<ITileDefinitionManager>(), map.Grid, map.GridCoords, 4);
            heart = em.SpawnEntity("SunriseHeartOfRatvar", map.GridCoords);
            var heartCoords = em.GetComponent<TransformComponent>(heart).Coordinates;
            em.GetComponent<HeartOfRatvarComponent>(heart).EnchantInteractionRange = range;
            em.GetComponent<HeartOfRatvarComponent>(heart).CurseDial = false;
            em.GetComponent<EnchantableItemComponent>(heart).AllowedEnchants =
                new HashSet<ProtoId<ItemEnchantPrototype>> { "SunriseTestRangeEnchant" };
            user = em.SpawnEntity("MobHuman", heartCoords.Offset(new Vector2(distance, 0)));
            server.System<ClockworkCultistSystem>().TryConvertCultist(user, giveConversionItem: false);
            source = em.SpawnEntity("SunriseClockworkSlab", heartCoords);
            server.System<SharedHandsSystem>().TryPickupAnyHand(user, source);
            server.System<ClockworkItemEnchantSystem>().TryOpenClockworkMagicMenu(source, user);
        });
        await server.WaitAssertion(() =>
        {
            Assert.That(server.System<ServerUserInterfaceSystem>().TryGetUiState<RadialSelectorBuiState>(
                source, RadialSelectorUiKey.Key, out var state), Is.True);
            Assert.That(state!.PersonalEntries[em.GetNetEntity(user)].Any(entry => entry.Id == $"item|{em.GetNetEntity(heart)}"),
                Is.EqualTo(accessible));
        });
        await ClockworkTestSetup.AssertPost(server, () => server.System<ClockworkItemEnchantSystem>().TryApplyEnchant(
            (heart, em.GetComponent<EnchantableItemComponent>(heart)), "SunriseTestRangeEnchant", user), Is.EqualTo(accessible));
        await server.WaitAssertion(() => Assert.That(em.HasComponent<ActiveItemEnchantComponent>(heart), Is.EqualTo(accessible)));
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task MissingEnchantTranslationHasExamineFallback()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid user = default, item = default;
        await server.WaitPost(() =>
        {
            user = em.SpawnEntity("MobHuman", map.GridCoords);
            item = em.SpawnEntity("Crowbar", map.GridCoords);
            em.EnsureComponent<EnchantableItemComponent>(item);
            server.System<SharedHandsSystem>().TryPickupAnyHand(user, item);
        });
        await ClockworkTestSetup.AssertPost(server, () => server.System<ItemEnchantSystem>().TryApplyEnchant(
            (item, em.GetComponent<EnchantableItemComponent>(item)), "SunriseTestMissingEnchantTranslation", user), Is.True);
        var text = await ClockworkTestSetup.Post(server, () =>
        {
            var examined = new ExaminedEvent(new FormattedMessage(), item, user, true, false);
            em.EventBus.RaiseLocalEvent(item, examined);
            return examined.GetTotalMessage().ToString();
        });
        await server.WaitAssertion(() => Assert.That(text, Does.Contain("sunrise-test-missing-enchant-translation")));
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task StaticRadialMenuUsesInheritedPrototypeName()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        NetEntity sourceNet = default;
        await server.WaitPost(() =>
        {
            var user = server.EntMan.SpawnEntity("MobHuman", map.GridCoords);
            server.PlayerMan.SetAttachedEntity(pair.Player!, user);
            var source = server.EntMan.SpawnEntity("SunriseClockworkSlab", map.GridCoords);
            server.EntMan.EnsureComponent<RadialSelectorComponent>(source).Prototypes =
                new List<EntProtoId> { "SunriseTestNamedRadialChild" };
            server.EntMan.Dirty(source, server.EntMan.GetComponent<RadialSelectorComponent>(source));
            sourceNet = server.EntMan.GetNetEntity(source);
        });
        await pair.RunTicksSync(10);
        await server.WaitPost(() => server.System<ServerUserInterfaceSystem>().OpenUi(
            server.EntMan.GetEntity(sourceNet), RadialSelectorUiKey.Key, pair.Player!.AttachedEntity!.Value));
        await pair.RunTicksSync(10);
        await pair.Client.WaitAssertion(() =>
        {
            var client = pair.Client;
            var source = client.EntMan.GetEntity(sourceNet);
            Assert.That(client.System<SharedUserInterfaceSystem>().TryGetOpenUi<RadialSelectorBoundUserInterface>(
                source, RadialSelectorUiKey.Key, out var bui), Is.True);
            var menu = (Control) typeof(RadialSelectorBoundUserInterface)
                .GetField("_menu", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(bui)!;
            var labels = Descendants(menu).OfType<RadialButton>().Select(button => button.Content);
            Assert.That(labels, Does.Contain("inherited radial choice"));
            Assert.That(labels, Does.Not.Contain("SunriseTestNamedRadialChild"));
        });
        await server.WaitPost(() => server.System<ServerUserInterfaceSystem>().CloseUi(
            server.EntMan.GetEntity(sourceNet), RadialSelectorUiKey.Key, pair.Player!.AttachedEntity!.Value));
        await pair.RunTicksSync(5);
        await pair.CleanReturnAsync();
    }

    private static IEnumerable<Control> Descendants(Control control)
    {
        foreach (var child in control.Children)
        {
            yield return child;
            foreach (var descendant in Descendants(child))
                yield return descendant;
        }
    }

    [TestCase(ClockworkCultStage.DemandsPower, false)]
    [TestCase(ClockworkCultStage.NeedHeart, true)]
    [TestCase(ClockworkCultStage.BreakSeals, false)]
    public async Task AlternateEnchantIdUsesMarkerPolicy(ClockworkCultStage stage, bool available)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid user = default, slab = default, ruleUid = default;
        var enchant = server.System<ClockworkItemEnchantSystem>();
        await server.WaitPost(() =>
        {
            ClockworkTestSetup.EnsureFloor(server.System<SharedMapSystem>(),
                server.ResolveDependency<ITileDefinitionManager>(), map.Grid, map.GridCoords, 3);
            var ticker = server.System<GameTicker>();
            ruleUid = ticker.AddGameRule((EntProtoId) "ClockworkCult");
            ticker.StartGameRule(ruleUid);
            var rule = em.GetComponent<ClockworkCultRuleComponent>(ruleUid);
            rule.Stage = stage;
            rule.RitualZones.Clear();
            rule.RitualZones.Add(("Тест", map.GridCoords));
            user = em.SpawnEntity("MobHuman", map.GridCoords);
            server.System<ClockworkCultistSystem>().TryConvertCultist(user, giveConversionItem: false, rule: rule);
            slab = em.SpawnEntity("SunriseClockworkSlab", map.GridCoords);
            em.GetComponent<EnchantableItemComponent>(slab).AllowedEnchants =
                new HashSet<ProtoId<ItemEnchantPrototype>> { "SunriseTestAlternateGuidance" };
            server.System<SharedHandsSystem>().TryPickupAnyHand(user, slab);
            enchant.OpenEnchantSelectionMenu(slab, (slab, em.GetComponent<EnchantableItemComponent>(slab)), user);
        });
        await server.WaitAssertion(() =>
        {
            var ui = server.System<ServerUserInterfaceSystem>();
            Assert.That(ui.TryGetUiState<RadialSelectorBuiState>(slab, RadialSelectorUiKey.Key, out var state), Is.True);
            var ids = state!.PersonalEntries[em.GetNetEntity(user)].Select(entry => entry.Id);
            Assert.That(ids.Contains($"enchant|{em.GetNetEntity(slab)}|SunriseTestAlternateGuidance"), Is.EqualTo(available));
        });
        await ClockworkTestSetup.AssertPost(server, () => enchant.TryApplyEnchant(
            (slab, em.GetComponent<EnchantableItemComponent>(slab)), "SunriseTestAlternateGuidance", user), Is.EqualTo(available));
        await server.WaitAssertion(() =>
        {
            Assert.That(em.HasComponent<ClockworkSlabRitualGuidanceEnchantComponent>(slab), Is.EqualTo(available));
            Assert.That(em.HasComponent<ActiveItemEnchantComponent>(slab), Is.EqualTo(available));
        });
        await server.WaitPost(() =>
        {
            server.System<GameTicker>().EndGameRule(ruleUid);
            em.DeleteEntity(ruleUid);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task AlternateRecipeIdsUseConstructionPolicy()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        var construction = server.System<RadialConstructionSystem>();
        EntityUid user = default, scarab = default, beacon = default;
        await server.WaitPost(() =>
        {
            ClockworkTestSetup.EnsureFloor(server.System<SharedMapSystem>(),
                server.ResolveDependency<ITileDefinitionManager>(), map.Grid, map.GridCoords, 3);
            user = em.SpawnEntity("MobHuman", map.GridCoords);
            scarab = em.SpawnEntity("SunriseMobCogscarab", map.GridCoords);
        });
        var areaRecipe = server.ProtoMan.Index((ProtoId<RadialStructureRecipePrototype>) "SunriseTestAlternateAreaRecipe");
        var builderRecipe = server.ProtoMan.Index((ProtoId<RadialStructureRecipePrototype>) "SunriseTestAlternateBuilderRecipe");
        await server.WaitAssertion(() =>
        {
            Assert.That(construction.CanConstruct(user, areaRecipe, quiet: true), Is.False);
            Assert.That(construction.CanConstruct(user, builderRecipe, quiet: true), Is.True);
            Assert.That(construction.CanConstruct(scarab, builderRecipe, quiet: true), Is.False);
        });
        await server.WaitPost(() =>
        {
            var station = em.SpawnEntity(null, map.GridCoords);
            var data = em.EnsureComponent<StationDataComponent>(station);
            server.System<StationSystem>().AddGridToStation(station, map.Grid, map.Grid.Comp, data);
        });
        await server.WaitAssertion(() => Assert.That(construction.CanConstruct(user, areaRecipe, quiet: true), Is.True));
        await server.WaitPost(() =>
        {
            beacon = em.SpawnEntity("SunriseHeraldsBeacon", map.GridCoords);
            if (!em.GetComponent<TransformComponent>(beacon).Anchored)
                server.System<SharedTransformSystem>().AnchorEntity(beacon);
        });
        await server.WaitAssertion(() =>
        {
            Assert.That(em.GetComponent<TransformComponent>(beacon).Anchored, Is.True);
            Assert.That(construction.CanConstruct(user, areaRecipe, quiet: true), Is.False);
            Assert.That(construction.CanConstruct(user, builderRecipe, quiet: true), Is.True);
        });
        await pair.CleanReturnAsync();
    }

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
