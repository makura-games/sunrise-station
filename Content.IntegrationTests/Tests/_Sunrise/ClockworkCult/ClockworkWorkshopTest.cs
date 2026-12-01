using Content.Server._Sunrise.ClockworkCult;
using Content.Server._Sunrise.ClockworkCult.GameRule;
using Content.Server._Sunrise.ClockworkCult.Structures;
using Content.Server.GameTicking;
using Content.Server.Lathe;
using Content.Server.Lathe.Components;
using Content.Server.Materials;
using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared.Damage;
using Content.Shared.Damage.Systems;
using Content.Shared.Interaction;
using Content.Shared.Lathe;
using Content.Shared.Materials;
using Content.Shared.Research.Prototypes;
using Content.Shared.Stacks;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Sunrise.ClockworkCult;

[TestFixture]
public sealed class ClockworkWorkshopTest
{
    private static readonly EntProtoId ClockworkGameRuleProtoId = "ClockworkCult";
    private static readonly EntProtoId WorkshopProtoId = "SunriseRatvarWorkshop";
    private static readonly ProtoId<MaterialPrototype> BrassMaterial = "Brass";
    private static readonly ProtoId<LatheRecipePrototype> SpearRecipeId = "SunriseClockworkRecipeSpear";
    private static readonly ProtoId<LatheRecipePrototype> BrassSheetRecipeId = "SunriseClockworkRecipeBrassSheet";

    [TestCase("SunriseClockworkRecipeRobe", "SunriseClothingOuterSuitClockRobe", "SunriseClockworkRobe")]
    [TestCase("SunriseClockworkRecipeCuirass", "SunriseClothingOuterArmorClockworkCuirass", "SunriseClockworkCuirass")]
    [TestCase("SunriseClockworkRecipeHelmet", "SunriseClothingHeadHelmetClockwork", "SunriseClockworkHelmet")]
    [TestCase("SunriseClockworkRecipeTreads", "SunriseClothingShoesBootsClockworkTreads", "SunriseClockworkTreads")]
    [TestCase("SunriseClockworkRecipeGauntlets", "SunriseClothingHandsGlovesClockworkGauntlets", "SunriseClockworkGauntlets")]
    [TestCase("SunriseClockworkRecipeVisor", "SunriseClothingEyesGlassesJudicialVisor", "SunriseJudicialVisor")]
    [TestCase("SunriseClockworkRecipeSword", "SunriseRustlessSword", "SunriseClockSword")]
    public async Task WorkshopResultAndMapMigrationUseCanonicalArsenal(string recipeId, string oldId, string canonicalId)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var migration = new Robust.Shared.Map.Events.BeforeEntityReadEvent();
        await server.WaitPost(() => server.EntMan.EventBus.RaiseEvent(EventSource.Local, migration));
        await server.WaitAssertion(() =>
        {
            var recipe = server.ProtoMan.Index<LatheRecipePrototype>(recipeId);
            Assert.That(recipe.Result?.Id, Is.EqualTo(canonicalId));
            Assert.That(migration.RenamedPrototypes.TryGetValue(oldId, out var migratedId) ? migratedId : null, Is.EqualTo(canonicalId));
            Assert.That(server.ProtoMan.HasIndex<EntityPrototype>(oldId), Is.False);
            Assert.That(server.ProtoMan.HasIndex<EntityPrototype>(canonicalId), Is.True);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ProductionLifecycleUpdatesWorkshopAppearanceWithoutPolling()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var appearance = server.System<SharedAppearanceSystem>();
        var map = await pair.CreateTestMap();
        ClockworkWorkshopVisualState started = default;
        ClockworkWorkshopVisualState stopped = default;

        await server.WaitPost(() =>
        {
            var workshop = entMan.SpawnEntity(WorkshopProtoId, map.GridCoords);
            entMan.EnsureComponent<LatheProducingComponent>(workshop);
            appearance.TryGetData(workshop, ClockworkWorkshopVisuals.State, out started);
            entMan.RemoveComponent<LatheProducingComponent>(workshop);
            appearance.TryGetData(workshop, ClockworkWorkshopVisuals.State, out stopped);
        });
        await server.WaitAssertion(() =>
        {
            Assert.That(started, Is.EqualTo(ClockworkWorkshopVisualState.Working));
            Assert.That(stopped, Is.EqualTo(ClockworkWorkshopVisualState.Idle));
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task DestructionPreservesSubSheetRemainder()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        await server.WaitAssertion(() =>
        {
            var workshop = server.EntMan.SpawnEntity(WorkshopProtoId, map.GridCoords);
            var storage = server.System<MaterialStorageSystem>();
            storage.TryChangeMaterialAmount(workshop, BrassMaterial, 150);
            server.EntMan.EventBus.RaiseLocalEvent(workshop, new Content.Shared.Destructible.DestructionEventArgs());
            Assert.That(storage.GetMaterialAmount(workshop, BrassMaterial), Is.EqualTo(50));
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ClockworkWorkshopLatheFlowTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var protoMan = server.ProtoMan;
        var ticker = server.System<GameTicker>();
        var ruleSys = server.System<ClockworkCultRuleSystem>();
        var cultistSys = server.System<ClockworkCultistSystem>();
        var workshopSys = server.System<ClockworkWorkshopSystem>();
        var latheSys = server.System<LatheSystem>();
        var storageSys = server.System<MaterialStorageSystem>();
        var stackSys = server.System<SharedStackSystem>();
        var appearanceSys = server.System<SharedAppearanceSystem>();
        var damageSys = server.System<DamageableSystem>();

        var map = await pair.CreateTestMap();
        var coords = map.GridCoords;

        EntityUid cultist = default;
        EntityUid workshop = default;
        EntityUid steelStack = default;
        ClockworkCultRuleComponent rule = default!;
        EntityUid ruleEnt = default;

        await server.WaitAssertion(() =>
        {
            ruleEnt = ticker.AddGameRule(ClockworkGameRuleProtoId);
            ticker.StartGameRule(ruleEnt);
            Assert.That(entMan.TryGetComponent(ruleEnt, out rule!), Is.True);

            cultist = entMan.SpawnEntity("MobHuman", coords);
            Assert.That(cultistSys.TryConvertCultist(cultist, giveConversionItem: false, rule: rule), Is.True);

            workshop = entMan.SpawnEntity(WorkshopProtoId, coords);
            Assert.That(entMan.TryGetComponent<ClockworkWorkshopComponent>(workshop, out var workshopComp), Is.True);
            Assert.That(entMan.TryGetComponent<LatheComponent>(workshop, out var latheComp), Is.True);
            Assert.That(entMan.TryGetComponent<MaterialStorageComponent>(workshop, out var storageComp), Is.True);

            // 0. Не-культист не может скормить верстаку даже не-стековый предмет с латунью в PhysicalComposition.
            var outsider = entMan.SpawnEntity("MobHuman", coords);
            var nonStackBrassItem = entMan.SpawnEntity("Crowbar", coords);
            entMan.EnsureComponent<MaterialComponent>(nonStackBrassItem);
            var brassComp = entMan.EnsureComponent<PhysicalCompositionComponent>(nonStackBrassItem);
            brassComp.MaterialComposition[BrassMaterial] = 100;

            var outsiderInteract = new InteractUsingEvent(outsider, nonStackBrassItem, workshop, coords);
            entMan.EventBus.RaiseLocalEvent(workshop, outsiderInteract);
            Assert.That(outsiderInteract.Handled, Is.True);
            Assert.That(entMan.Deleted(nonStackBrassItem), Is.False);
            Assert.That(storageSys.GetMaterialAmount(workshop, BrassMaterial, storageComp), Is.EqualTo(0));
            entMan.QueueDeleteEntity(nonStackBrassItem);
            entMan.QueueDeleteEntity(outsider);

            // 1. Конверсия стали 5:1 (12 листов стали -> 2 листа латуни = 200 ед., 2 листа стали остаётся).
            steelStack = entMan.SpawnEntity("SheetSteel1", coords);
            var steelComp = entMan.GetComponent<StackComponent>(steelStack);
            stackSys.SetCount((steelStack, steelComp), 12);

            Assert.That(workshopSys.TryConvertStack((workshop, workshopComp!), (steelStack, steelComp), cultist), Is.True);
            Assert.That(steelComp.Count, Is.EqualTo(2));
            Assert.That(storageSys.GetMaterialAmount(workshop, BrassMaterial, storageComp), Is.EqualTo(200));

            Assert.That(
                appearanceSys.TryGetData<ClockworkWorkshopVisualState>(workshop, ClockworkWorkshopVisuals.State, out var insertState),
                Is.True);
            Assert.That(insertState, Is.EqualTo(ClockworkWorkshopVisualState.Inserting));

            // 2. Списание и возврат ClockworkPower при постановке/отмене очереди.
            ruleSys.AdjustClockworkPower(500, rule);
            var powerBeforeQueue = rule.ClockworkPower;
            var spearRecipe = protoMan.Index(SpearRecipeId);

            Assert.That(latheSys.TryAddToQueue(workshop, spearRecipe, 1, latheComp), Is.True);
            Assert.That(rule.ClockworkPower, Is.EqualTo(powerBeforeQueue - spearRecipe.PowerCost));
            Assert.That(storageSys.GetMaterialAmount(workshop, BrassMaterial, storageComp), Is.EqualTo(100));
            Assert.That(latheComp!.Queue.Count, Is.EqualTo(1));

            // Отменяем партию в очереди — и энергия, и латунь должны полностью вернуться.
            var deleteMsg = new LatheDeleteRequestMessage(0) { Actor = cultist };
            latheSys.OnLatheDeleteRequestMessage(workshop, latheComp, ref deleteMsg);

            Assert.That(latheComp.Queue.Count, Is.EqualTo(0));
            Assert.That(rule.ClockworkPower, Is.EqualTo(powerBeforeQueue));
            Assert.That(storageSys.GetMaterialAmount(workshop, BrassMaterial, storageComp), Is.EqualTo(200));

            // 3. Печать рецепта с 0 материалов (SheetBrass1 за 200 энергии).
            storageSys.TryChangeMaterialAmount(workshop, BrassMaterial, -200, storageComp);
            Assert.That(storageSys.GetMaterialAmount(workshop, BrassMaterial, storageComp), Is.EqualTo(0));

            var powerBeforeBrass = rule.ClockworkPower;
            var brassRecipe = protoMan.Index(BrassSheetRecipeId);
            Assert.That(brassRecipe.Materials.Count, Is.EqualTo(0));
            Assert.That(latheSys.TryAddToQueue(workshop, brassRecipe, 1, latheComp), Is.True);
            Assert.That(latheSys.TryStartProducing(workshop, latheComp), Is.True);
            Assert.That(rule.ClockworkPower, Is.EqualTo(powerBeforeBrass - brassRecipe.PowerCost));
        });

        // Ждём завершения печати рецепта (2с) и автосброса InsertingUntil (1.5с).
        await pair.RunSeconds(2.5f);

        await server.WaitAssertion(() =>
        {
            // Проверяем, что SheetBrass1 заспавнился, а визуал вернулся в Idle.
            var brassFound = 0;
            var stackQuery = entMan.EntityQueryEnumerator<StackComponent>();
            while (stackQuery.MoveNext(out var uid, out var stack))
            {
                if (stack.StackTypeId == "Brass")
                {
                    brassFound += stack.Count;
                    entMan.QueueDeleteEntity(uid);
                }
            }

            Assert.That(brassFound, Is.GreaterThanOrEqualTo(1));
            Assert.That(
                appearanceSys.TryGetData<ClockworkWorkshopVisualState>(workshop, ClockworkWorkshopVisuals.State, out var idleState),
                Is.True);
            Assert.That(idleState, Is.EqualTo(ClockworkWorkshopVisualState.Idle));

            // 4. Разрушение верстака через физический урон (Injurable + DamageTrigger 400) и дроп накопленной латуни.
            var storageComp = entMan.GetComponent<MaterialStorageComponent>(workshop);
            storageSys.TryChangeMaterialAmount(workshop, BrassMaterial, 300, storageComp);
            Assert.That(storageSys.GetMaterialAmount(workshop, BrassMaterial, storageComp), Is.EqualTo(300));

            ruleSys.AdjustClockworkPower(500, rule);
            var lathe = entMan.GetComponent<LatheComponent>(workshop);
            Assert.That(latheSys.TryAddToQueue(workshop, protoMan.Index(SpearRecipeId), 2, lathe), Is.True);
            Assert.That(latheSys.TryStartProducing(workshop, lathe), Is.True);
            Assert.That(storageSys.GetMaterialAmount(workshop, BrassMaterial, storageComp), Is.EqualTo(100));

            var destroyDmg = new DamageSpecifier();
            destroyDmg.DamageDict["Blunt"] = 700;
            Assert.That(damageSys.TryChangeDamage(workshop, destroyDmg, out var dealtDmg, ignoreVariance: true), Is.True);
            Assert.That(dealtDmg.GetTotal().Float(), Is.GreaterThanOrEqualTo(400f));
        });

        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.Deleted(workshop), Is.True);

            var droppedBrass = 0;
            var stackQuery = entMan.EntityQueryEnumerator<StackComponent>();
            while (stackQuery.MoveNext(out _, out var stack))
            {
                if (stack.StackTypeId == "Brass")
                    droppedBrass += stack.Count;
            }

            // 3 листа из MaterialStorage + 3..6 листов из SpawnEntitiesBehavior при разрушении.
            Assert.That(droppedBrass, Is.InRange(6, 9));
            entMan.DeleteEntity(ruleEnt);
        });

        await pair.CleanReturnAsync();
    }
}
