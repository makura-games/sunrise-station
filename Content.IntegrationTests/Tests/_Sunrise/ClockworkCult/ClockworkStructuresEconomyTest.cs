using System;
using System.Numerics;
using Content.Server._Sunrise.ClockworkCult;
using Content.Server._Sunrise.ClockworkCult.GameRule;
using Content.Server._Sunrise.Doors;
using Content.Shared._Sunrise.Doors;
using Content.Server._Sunrise.ClockworkCult.Structures;
using Content.Server.GameTicking;
using Content.Server.Lathe;
using Content.Server.Lathe.Components;
using Content.Server.Materials;
using Content.Server.Power.Components;
using Content.Server.Power.EntitySystems;
using Content.Server.Station.Systems;
using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared._Sunrise.BloodCult.Components;
using Content.Shared.Stunnable;
using Content.Shared.StatusEffectNew;
using Content.Shared._Sunrise.Disguise;
using Content.Shared._Sunrise.RadialConstruction;
using Content.Shared.Body.Components;
using Content.Shared.Buckle;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.Destructible;
using Content.Shared.Doors.Systems;
using Content.Shared.Interaction;
using Content.Shared.Lathe;
using Content.Shared.Maps;
using Content.Shared.Materials;
using Content.Shared.Mindshield.Components;
using Content.Shared.Mind;
using Content.Shared.Mind.Components;
using Content.Shared.Power.Components;
using Content.Shared.Power.EntitySystems;
using Content.Shared.Research.Prototypes;
using Content.Shared.Stacks;
using Content.Shared.Station.Components;
using Content.Shared.Warps;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;
using ServerUserInterfaceSystem = Robust.Server.GameObjects.UserInterfaceSystem;

namespace Content.IntegrationTests.Tests._Sunrise.ClockworkCult;

[TestFixture]
public sealed class ClockworkStructuresEconomyTest
{
    private static readonly EntProtoId ClockworkGameRuleProtoId = "ClockworkCult";
    private static readonly EntProtoId WorkshopProtoId = "SunriseRatvarWorkshop";
    private static readonly ProtoId<MaterialPrototype> BrassMaterial = "Brass";
    private static readonly ProtoId<LatheRecipePrototype> SpearRecipeId = "SunriseClockworkRecipeSpear";
    private static readonly ProtoId<LatheRecipePrototype> BrassSheetRecipeId = "SunriseClockworkRecipeBrassSheet";

    [TestPrototypes]
    private const string Prototypes = """
- type: radialStructureRecipe
  id: SunriseTestClockworkZeroQuota
  category: ClockworkTest
  name: clockwork-structure-cogscarab-fabricator
  resultConstruction: TableBrass
  resultPrototype: SunriseCogscarabFabricator
  maxCountPerMap: 0
  icon:
    sprite: _Sunrise/ClockworkCult/Structures/structures.rsi
    state: fabricator

- type: radialStructureRecipe
  id: SunriseTestQuotaOne
  category: ClockworkQuotaTest
  name: clockwork-structure-cogscarab-fabricator
  resultConstruction: SunriseTestQuotaOneConstruction
  resultPrototype: SunriseCogscarabFabricator
  maxCountPerMap: 1
  icon:
    sprite: _Sunrise/ClockworkCult/Structures/structures.rsi
    state: fabricator

- type: construction
  id: SunriseTestQuotaOneConstruction
  parent: SunriseCogscarabFabricator
  hide: true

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

    private static EntityUid AddStationGrid(IEntityManager em, EntityUid grid)
    {
        var station = em.SpawnEntity(null, new EntityCoordinates(grid, 0, 0));
        em.AddComponent<StationDataComponent>(station);
        em.System<StationSystem>().AddGridToStation(station, grid);
        return station;
    }

    /// <summary>
    /// Проверяет экономику маяка (зонная политика, лечение/очистка, отключение при откреплении/маскировке),
    /// алтаря (сброс, конверсия и извлечение души в фазе 2 без культиста) и шестерни в APC.
    /// </summary>
    [Test]
    public async Task BeaconAltarAndIntegrationCogFlowTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var ticker = server.System<GameTicker>();
        var cultistSys = server.System<ClockworkCultistSystem>();
        var damageSys = server.System<DamageableSystem>();
        var solutionSys = server.System<SharedSolutionContainerSystem>();
        var xformSys = server.System<SharedTransformSystem>();
        var appearanceSys = server.System<SharedAppearanceSystem>();
        var disguiseSys = server.System<DisguiseSystem>();
        var buckleSys = server.System<SharedBuckleSystem>();
        var batterySys = server.System<SharedBatterySystem>();
        var policy = server.System<ClockworkConstructionPolicySystem>();
        var maps = server.System<SharedMapSystem>();
        var tiles = server.ResolveDependency<ITileDefinitionManager>();

        var map = await pair.CreateTestMap();
        var other = await pair.CreateTestMap();
        var coords = map.GridCoords;
        var eastCoords = new EntityCoordinates(map.Grid, 10.5f, 0.5f);

        ClockworkCultRuleComponent rule = default!;
        EntityUid ruleEnt = default, cultist = default, beacon = default, duplicateBeacon = default;
        EntityUid secondStationBeacon = default, scarab = default, altar = default, victimConvert = default, victimExtract = default, apc = default;
        EntityUid extractionMind = default, mindedVictim = default;
        int powerBeforeBeacon = 0, powerBeforeAltar = 0, powerBeforeCog = 0;
        float chargeBeforeCog = 0f;

        await server.WaitAssertion(() =>
        {
            for (var x = 0; x <= 10; x++)
                maps.SetTile(map.Grid, new Vector2i(x, 0), new Tile(tiles["Plating"].TileId));
            AddStationGrid(em, map.Grid);
            AddStationGrid(em, other.Grid);
            var eastPoint = em.SpawnEntity(null, eastCoords);
            em.AddComponent<WarpPointComponent>(eastPoint).Location = "Восток";

            ruleEnt = ticker.AddGameRule(ClockworkGameRuleProtoId);
            ticker.StartGameRule(ruleEnt);
            rule = em.GetComponent<ClockworkCultRuleComponent>(ruleEnt);

            cultist = em.SpawnEntity("MobHuman", coords);
            Assert.That(cultistSys.TryConvertCultist(cultist, giveConversionItem: false, rule: rule), Is.True);
            damageSys.TryChangeDamage(cultist, new DamageSpecifier { DamageDict = { ["Blunt"] = 30 } }, ignoreResistances: true);

            var bloodstream = em.GetComponent<BloodstreamComponent>(cultist);
            Assert.That(solutionSys.TryGetSolution(cultist, bloodstream.BloodSolutionName, out var bloodSoln, out _), Is.True);
            solutionSys.TryAddReagent(bloodSoln!.Value, "Holywater", 15);

            scarab = em.SpawnEntity("SunriseMobCogscarab", coords);
            em.GetComponent<CogscarabComponent>(scarab).WindUpSeconds = 30f;

            // Политика маяков: активен 1 на зону, разные зоны/станции разрешены, дубликат и космос неактивны.
            beacon = em.SpawnEntity("SunriseHeraldsBeacon", coords);
            duplicateBeacon = em.SpawnEntity("SunriseHeraldsBeacon", coords);
            secondStationBeacon = em.SpawnEntity("SunriseHeraldsBeacon", other.GridCoords);
            var spaceBeacon = em.SpawnEntity("SunriseHeraldsBeacon", new EntityCoordinates(map.Grid, 30, 0));

            Assert.That(policy.IsActiveBeacon(beacon), Is.True);
            Assert.That(policy.IsActiveBeacon(duplicateBeacon), Is.False);
            Assert.That(policy.IsActiveBeacon(secondStationBeacon), Is.True);
            Assert.That(policy.IsActiveBeacon(spaceBeacon), Is.False);
            em.DeleteEntity(eastPoint);
            Assert.That(policy.IsActiveBeacon(beacon), Is.True);
            em.DeleteEntity(duplicateBeacon);
            em.DeleteEntity(secondStationBeacon);
            em.DeleteEntity(spaceBeacon);

            powerBeforeBeacon = rule.ClockworkPower;
        });

        await pair.RunSeconds(2.5f);

        await server.WaitAssertion(() =>
        {
            Assert.That(rule.ClockworkPower, Is.GreaterThan(powerBeforeBeacon));
            Assert.That(damageSys.GetPositiveDamage((cultist, em.GetComponent<DamageableComponent>(cultist))).GetTotal().Float(), Is.LessThan(30f));
            var bloodstream = em.GetComponent<BloodstreamComponent>(cultist);
            solutionSys.TryGetSolution(cultist, bloodstream.BloodSolutionName, out _, out var bloodSol);
            Assert.That(bloodSol!.GetTotalPrototypeQuantity("Holywater").Float(), Is.Zero);
            Assert.That(em.GetComponent<CogscarabComponent>(scarab).WindUpSeconds, Is.GreaterThan(40f));

            // Открепление -> Off и остановка; маскировка -> остановка.
            xformSys.Unanchor(beacon, em.GetComponent<TransformComponent>(beacon));
            appearanceSys.TryGetData<HeraldsBeaconVisualState>(beacon, HeraldsBeaconVisuals.State, out var offState);
            Assert.That(offState, Is.EqualTo(HeraldsBeaconVisualState.Off));
            powerBeforeBeacon = rule.ClockworkPower;
        });

        await pair.RunSeconds(2.5f);
        await server.WaitAssertion(() =>
        {
            Assert.That(rule.ClockworkPower, Is.EqualTo(powerBeforeBeacon));
            xformSys.AnchorEntity((beacon, em.GetComponent<TransformComponent>(beacon)));
            var disguisable = em.EnsureComponent<DisguisableComponent>(beacon);
            disguisable.DisguisePrototypes.Add("TableBrass");
            Assert.That(disguiseSys.TryDisguise((beacon, disguisable), "TableBrass"), Is.True);
            powerBeforeBeacon = rule.ClockworkPower;
        });

        await pair.RunSeconds(2.5f);
        await server.WaitAssertion(() =>
        {
            Assert.That(rule.ClockworkPower, Is.EqualTo(powerBeforeBeacon));
            em.DeleteEntity(beacon);
            em.DeleteEntity(scarab);
            em.DeleteEntity(cultist);
        });

        // Алтарь: сброс при смене жертвы, конверсия и извлечение души в фазе 2 без культиста.
        EntityUid altarCultist = default;
        await server.WaitAssertion(() =>
        {
            altarCultist = em.SpawnEntity("MobHuman", coords.Offset(new Vector2(0.5f, 0)));
            Assert.That(cultistSys.TryConvertCultist(altarCultist, giveConversionItem: false, rule: rule), Is.True);
            altar = em.SpawnEntity("SunriseAltarCredence", coords);
            var altarComp = em.GetComponent<ClockworkAltarComponent>(altar);

            var firstVictim = em.SpawnEntity("MobHuman", coords);
            Assert.That(buckleSys.TryBuckle(firstVictim, altarCultist, altar), Is.True);
            altarComp.RitualVictim = firstVictim;
            altarComp.RitualSeconds = 5;
            buckleSys.Unbuckle((firstVictim, null), altarCultist);
            Assert.That(altarComp.RitualSeconds, Is.Zero);
            em.DeleteEntity(firstVictim);

            victimConvert = em.SpawnEntity("MobHuman", coords);
            var conversionMind = server.System<SharedMindSystem>().CreateMind(null, "Altar conversion");
            server.System<SharedMindSystem>().TransferTo(conversionMind, victimConvert);
            Assert.That(buckleSys.TryBuckle(victimConvert, altarCultist, altar), Is.True);
            altarComp.RitualVictim = victimConvert;
            altarComp.RitualSeconds = altarComp.ConvertThresholdSeconds - 1;
            altarComp.NextSecond = TimeSpan.Zero;
            powerBeforeAltar = rule.ClockworkPower;
        });

        await pair.RunSeconds(2.2f);

        await server.WaitAssertion(() =>
        {
            Assert.That(cultistSys.IsCultist(victimConvert), Is.True);
            Assert.That(rule.ClockworkPower, Is.GreaterThan(powerBeforeAltar));
            buckleSys.TryUnbuckle(victimConvert, altarCultist);

            victimExtract = em.SpawnEntity("MobHuman", coords);
            var extractionVictimMind = server.System<SharedMindSystem>().CreateMind(null, "Altar extraction");
            server.System<SharedMindSystem>().TransferTo(extractionVictimMind, victimExtract);
            em.EnsureComponent<MindShieldComponent>(victimExtract);
            Assert.That(buckleSys.TryBuckle(victimExtract, altarCultist, altar), Is.True);
            var altarComp = em.GetComponent<ClockworkAltarComponent>(altar);
            altarComp.RitualVictim = victimExtract;
            altarComp.RitualSeconds = altarComp.SoulExtractThresholdSeconds - 1;
            altarComp.NextSecond = TimeSpan.Zero;
            powerBeforeAltar = rule.ClockworkPower;

            // Уводим культистов далеко — фаза извлечения души завершается без них.
            xformSys.SetCoordinates(altarCultist, coords.Offset(new Vector2(10, 0)));
            xformSys.SetCoordinates(victimConvert, coords.Offset(new Vector2(10, 0)));
        });

        await pair.RunSeconds(2.2f);

        await server.WaitAssertion(() =>
        {
            Assert.That(em.Deleted(victimExtract), Is.True);
            Assert.That(rule.ClockworkPower, Is.GreaterThan(powerBeforeAltar));
            Assert.That(em.EntityQuery<ClockworkSoulVesselComponent>(), Is.Not.Empty);

            // Повторяем извлечение с разумом: алтарь переносит и оффлайн-душу, не подменяя её поиском гостроли.
            xformSys.SetCoordinates(altarCultist, coords);
            mindedVictim = em.SpawnEntity("MobHuman", coords);
            em.EnsureComponent<MindShieldComponent>(mindedVictim);
            var minds = server.System<SharedMindSystem>();
            (extractionMind, _) = minds.CreateMind(null, "Altar soul");
            minds.TransferTo(extractionMind, mindedVictim);
            Assert.That(buckleSys.TryBuckle(mindedVictim, altarCultist, altar), Is.True);
            var altarComp = em.GetComponent<ClockworkAltarComponent>(altar);
            altarComp.RitualVictim = mindedVictim;
            altarComp.RitualSeconds = altarComp.SoulExtractThresholdSeconds - 1;
            altarComp.NextSecond = TimeSpan.Zero;
            xformSys.SetCoordinates(altarCultist, coords.Offset(new Vector2(10, 0)));
        });

        await pair.RunSeconds(2.2f);

        await server.WaitAssertion(() =>
        {
            Assert.That(em.Deleted(mindedVictim), Is.True);
            var destination = em.GetComponent<MindComponent>(extractionMind).OwnedEntity;
            Assert.That(destination, Is.Not.Null);
            Assert.That(em.HasComponent<ClockworkSoulVesselComponent>(destination!.Value), Is.True);
            Assert.That(server.System<SharedMindSystem>().TryGetMind(destination.Value, out var capturedMind, out _), Is.True);
            Assert.That(capturedMind, Is.EqualTo(extractionMind));
            em.QueueDeleteEntity(altar);

            // IntegrationCog в APC.
            apc = em.SpawnEntity("APCBasic", coords);
            em.GetComponent<ApcComponent>(apc).MainBreakerEnabled = true;
            var battery = em.GetComponent<BatteryComponent>(apc);
            batterySys.SetCharge((apc, battery), battery.MaxCharge);
            chargeBeforeCog = batterySys.GetCharge(apc).Charge;
            em.EnsureComponent<IntegrationCogApcComponent>(apc);
            powerBeforeCog = rule.ClockworkPower;
        });

        await pair.RunSeconds(2.5f);

        await server.WaitAssertion(() =>
        {
            Assert.That(rule.ClockworkPower, Is.GreaterThan(powerBeforeCog));
            var battery = em.GetComponent<BatteryComponent>(apc);
            Assert.That(batterySys.GetCharge(apc).Charge, Is.LessThan(chargeBeforeCog));
            Assert.That(em.GetComponent<PowerNetworkBatteryComponent>(apc).CanCharge, Is.False);

            batterySys.SetCharge((apc, battery), battery.MaxCharge * 0.2f);
        });

        await pair.RunSeconds(2.5f);

        await server.WaitAssertion(() =>
        {
            Assert.That(em.GetComponent<PowerNetworkBatteryComponent>(apc).CanCharge, Is.True);
            em.GetComponent<ApcComponent>(apc).MainBreakerEnabled = false;
            powerBeforeCog = rule.ClockworkPower;
        });

        await pair.RunSeconds(2.5f);

        await server.WaitAssertion(() =>
        {
            Assert.That(rule.ClockworkPower, Is.EqualTo(powerBeforeCog));
            em.DeleteEntity(ruleEnt);
            em.DeleteEntity(map.MapUid);
            em.DeleteEntity(other.MapUid);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// Проверяет цикл работы верстака Ратвара: защиту от не-культистов, переплавку стали, возврат при отмене, печать и дроп с остатком при разрушении.
    /// </summary>
    [Test]
    public async Task WorkshopFlowAndDestructionTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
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

        EntityUid cultist = default, workshop = default, ruleEnt = default;
        ClockworkCultRuleComponent rule = default!;

        await server.WaitAssertion(() =>
        {
            ruleEnt = ticker.AddGameRule(ClockworkGameRuleProtoId);
            ticker.StartGameRule(ruleEnt);
            rule = em.GetComponent<ClockworkCultRuleComponent>(ruleEnt);

            cultist = em.SpawnEntity("MobHuman", coords);
            Assert.That(cultistSys.TryConvertCultist(cultist, giveConversionItem: false, rule: rule), Is.True);

            workshop = em.SpawnEntity(WorkshopProtoId, coords);
            var workshopComp = em.GetComponent<ClockworkWorkshopComponent>(workshop);
            var latheComp = em.GetComponent<LatheComponent>(workshop);
            var storageComp = em.GetComponent<MaterialStorageComponent>(workshop);

            // Не-культист не может скормить материал.
            var outsider = em.SpawnEntity("MobHuman", coords);
            var nonStackItem = em.SpawnEntity("Crowbar", coords);
            em.EnsureComponent<MaterialComponent>(nonStackItem);
            em.EnsureComponent<PhysicalCompositionComponent>(nonStackItem).MaterialComposition[BrassMaterial] = 100;
            var outsiderInteract = new InteractUsingEvent(outsider, nonStackItem, workshop, coords);
            em.EventBus.RaiseLocalEvent(workshop, outsiderInteract);
            Assert.That(outsiderInteract.Handled, Is.True);
            Assert.That(storageSys.GetMaterialAmount(workshop, BrassMaterial, storageComp), Is.Zero);
            em.QueueDeleteEntity(nonStackItem);
            em.QueueDeleteEntity(outsider);

            // Переплавка стали в латунь.
            var steelStack = em.SpawnEntity("SheetSteel1", coords);
            var steelComp = em.GetComponent<StackComponent>(steelStack);
            stackSys.SetCount((steelStack, steelComp), 12);
            Assert.That(workshopSys.TryConvertStack((workshop, workshopComp), (steelStack, steelComp), cultist), Is.True);
            Assert.That(steelComp.Count, Is.EqualTo(2));
            Assert.That(storageSys.GetMaterialAmount(workshop, BrassMaterial, storageComp), Is.EqualTo(200));

            appearanceSys.TryGetData<ClockworkWorkshopVisualState>(workshop, ClockworkWorkshopVisuals.State, out var insertState);
            Assert.That(insertState, Is.EqualTo(ClockworkWorkshopVisualState.Inserting));

            // Постановка и отмена очереди возвращают энергию и латунь.
            ruleSys.AdjustClockworkPower(500, rule);
            var powerBefore = rule.ClockworkPower;
            var spearRecipe = protoMan.Index(SpearRecipeId);
            Assert.That(latheSys.TryAddToQueue(workshop, spearRecipe, 1, latheComp), Is.True);
            Assert.That(rule.ClockworkPower, Is.LessThan(powerBefore));
            var deleteMsg = new LatheDeleteRequestMessage(0) { Actor = cultist };
            latheSys.OnLatheDeleteRequestMessage(workshop, latheComp, ref deleteMsg);
            Assert.That(rule.ClockworkPower, Is.EqualTo(powerBefore));
            Assert.That(storageSys.GetMaterialAmount(workshop, BrassMaterial, storageComp), Is.EqualTo(200));

            // Печать листа латуни с 0 материалов.
            storageSys.TryChangeMaterialAmount(workshop, BrassMaterial, -200, storageComp);
            var brassRecipe = protoMan.Index(BrassSheetRecipeId);
            Assert.That(latheSys.TryAddToQueue(workshop, brassRecipe, 1, latheComp), Is.True);
            Assert.That(latheSys.TryStartProducing(workshop, latheComp), Is.True);
        });

        await pair.RunSeconds(2.5f);

        await server.WaitAssertion(() =>
        {
            var printed = 0;
            var stacks = em.EntityQueryEnumerator<StackComponent>();
            while (stacks.MoveNext(out var uid, out var stack))
            {
                if (stack.StackTypeId == "Brass")
                {
                    printed += stack.Count;
                    em.QueueDeleteEntity(uid);
                }
            }
            Assert.That(printed, Is.GreaterThanOrEqualTo(1));
            appearanceSys.TryGetData<ClockworkWorkshopVisualState>(workshop, ClockworkWorkshopVisuals.State, out var idleState);
            Assert.That(idleState, Is.EqualTo(ClockworkWorkshopVisualState.Idle));

            // Проверка сохранения дробного остатка (< 100) при разрушении на отдельном верстаке.
            var remainderWorkshop = em.SpawnEntity(WorkshopProtoId, coords);
            storageSys.TryChangeMaterialAmount(remainderWorkshop, BrassMaterial, 150);
            em.EventBus.RaiseLocalEvent(remainderWorkshop, new DestructionEventArgs());
            Assert.That(storageSys.GetMaterialAmount(remainderWorkshop, BrassMaterial), Is.EqualTo(50));
            em.QueueDeleteEntity(remainderWorkshop);

            // Физическое разрушение верстака дропает латунь.
            storageSys.TryChangeMaterialAmount(workshop, BrassMaterial, 300);
            damageSys.TryChangeDamage(workshop, new DamageSpecifier { DamageDict = { ["Blunt"] = 700 } }, ignoreVariance: true);
        });

        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(em.Deleted(workshop), Is.True);
            var droppedBrass = 0;
            var stacks = em.EntityQueryEnumerator<StackComponent>();
            while (stacks.MoveNext(out _, out var stack))
            {
                if (stack.StackTypeId == "Brass")
                    droppedBrass += stack.Count;
            }
            Assert.That(droppedBrass, Is.GreaterThanOrEqualTo(3));
            em.DeleteEntity(ruleEnt);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// Проверяет строительство из SunriseWallGear и общую реакцию латунных и рунических шлюзов.
    /// </summary>
    [TestCase("PinionAirlock")]
    [TestCase("PinionAirlockGlass")]
    public async Task WallGearAndPinionAirlockTest(string prototype)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var xformSys = server.System<SharedTransformSystem>();
        var stackSys = server.System<SharedStackSystem>();
        var damageSys = server.System<DamageableSystem>();
        var doorSys = server.System<SharedDoorSystem>();
        var powerReceiverSys = server.System<PowerReceiverSystem>();
        var lookupSys = server.System<EntityLookupSystem>();
        var map = await pair.CreateTestMap();
        var coords = map.GridCoords;
        var coords2 = new EntityCoordinates(coords.EntityId, coords.Position + new Vector2(2, 0));
        var previousNegativeVariance = 0f;
        var previousPositiveVariance = 0f;

        EntityUid builder1 = default, builder2 = default, anchoredGear = default, unanchoredGear = default, pinionDoor = default, outsider = default;
        EntityUid bloodDoor = default, bloodOutsider = default, bloodCultist = default, construct = default;

        await server.WaitAssertion(() =>
        {
            ClockworkTestSetup.EnsureFloor(server.System<SharedMapSystem>(),
                server.ResolveDependency<ITileDefinitionManager>(), map.Grid, coords, 5);
            builder1 = em.SpawnEntity("MobHuman", coords);
            anchoredGear = em.SpawnEntity("SunriseWallGear", coords);
            var brass1 = em.SpawnEntity("SheetBrass1", coords);
            stackSys.SetCount((brass1, em.GetComponent<StackComponent>(brass1)), 2);
            var ev1 = new InteractUsingEvent(builder1, brass1, anchoredGear, coords);
            em.EventBus.RaiseLocalEvent(anchoredGear, ev1);
            Assert.That(ev1.Handled, Is.True);

            builder2 = em.SpawnEntity("MobHuman", coords2);
            unanchoredGear = em.SpawnEntity("SunriseWallGear", coords2);
            xformSys.Unanchor(unanchoredGear, em.GetComponent<TransformComponent>(unanchoredGear));
            var brass2 = em.SpawnEntity("SheetBrass1", coords2);
            stackSys.SetCount((brass2, em.GetComponent<StackComponent>(brass2)), 2);
            var ev2 = new InteractUsingEvent(builder2, brass2, unanchoredGear, coords2);
            em.EventBus.RaiseLocalEvent(unanchoredGear, ev2);
            Assert.That(ev2.Handled, Is.True);
        });

        await pair.RunSeconds(3.0f);

        await server.WaitAssertion(() =>
        {
            Assert.That(em.Deleted(anchoredGear), Is.True);
            Assert.That(em.Deleted(unanchoredGear), Is.True);

            var foundClock = false;
            var foundFalse = false;
            foreach (var ent in lookupSys.GetEntitiesInRange(coords, 1.5f))
            {
                if (em.GetComponent<MetaDataComponent>(ent).EntityPrototype?.ID == "WallClock")
                    foundClock = true;
            }
            foreach (var ent in lookupSys.GetEntitiesInRange(coords2, 1.5f))
            {
                if (em.GetComponent<MetaDataComponent>(ent).EntityPrototype?.ID == "WallClockFalse")
                    foundFalse = true;
            }
            Assert.That(foundClock, Is.True);
            Assert.That(foundFalse, Is.True);

            var doorCoords = new EntityCoordinates(coords.EntityId, coords.Position + new Vector2(4, 0));
            // Убираем случайный разброс только на время точной проверки базового урона шлюза.
            previousNegativeVariance = damageSys.NegativeVariance;
            previousPositiveVariance = damageSys.PositiveVariance;
            damageSys.NegativeVariance = damageSys.PositiveVariance = 0f;
            pinionDoor = em.SpawnEntity(prototype, doorCoords);
            powerReceiverSys.SetNeedsPower(pinionDoor, false);
            outsider = em.SpawnEntity("MobHuman", new EntityCoordinates(coords.EntityId, coords.Position + new Vector2(4, 2)));
            var bloodCoords = new EntityCoordinates(coords.EntityId, coords.Position + new Vector2(-4, 0));
            bloodDoor = em.SpawnEntity("AirlockGlassCult", bloodCoords);
            powerReceiverSys.SetNeedsPower(bloodDoor, false);
            bloodOutsider = em.SpawnEntity("MobHuman",
                new EntityCoordinates(coords.EntityId, coords.Position + new Vector2(-4, 2)));
            bloodCultist = em.SpawnEntity("MobHuman", bloodCoords);
            em.EnsureComponent<BloodCultistComponent>(bloodCultist);
            construct = em.SpawnEntity("MobHuman", bloodCoords);
            em.EnsureComponent<ConstructComponent>(construct);
        });

        await pair.RunTicksSync(2);

        await server.WaitAssertion(() =>
        {
            // Чистая проверка не наказывает; отказ TryOpen оглушает и отбрасывает без прямого урона.
            Assert.That(powerReceiverSys.IsPowered(pinionDoor), Is.True);
            em.EnsureComponent<ClockworkCultistComponent>(builder1);
            Assert.That(doorSys.CanOpen(pinionDoor, user: builder1), Is.True);
            var outsiderDmg = em.GetComponent<DamageableComponent>(outsider);
            var dmgBefore = damageSys.GetPositiveDamage((outsider, outsiderDmg)).GetTotal().Float();
            Assert.That(doorSys.CanOpen(pinionDoor, user: outsider, quiet: true), Is.False);
            Assert.That(damageSys.GetPositiveDamage((outsider, outsiderDmg)).GetTotal().Float(), Is.EqualTo(dmgBefore));

            Assert.That(doorSys.TryOpen(pinionDoor, user: outsider), Is.False);
            var dmgAfterFirst = damageSys.GetPositiveDamage((outsider, outsiderDmg)).GetTotal().Float();
            Assert.That(dmgAfterFirst, Is.EqualTo(dmgBefore));
            Assert.That(server.System<SharedStunSystem>().IsParalyzed(outsider), Is.True);
            var status = server.System<StatusEffectsSystem>();
            Assert.That(status.TryGetTime(outsider, SharedStunSystem.StunId, out var stunTime), Is.True);
            Assert.That(stunTime.EndEffectTime - server.ResolveDependency<IGameTiming>().CurTime, Is.EqualTo(TimeSpan.FromSeconds(4)));
            var velocity = em.GetComponent<Robust.Shared.Physics.Components.PhysicsComponent>(outsider).LinearVelocity;
            Assert.That(velocity.LengthSquared(), Is.GreaterThan(0f));

            Assert.That(doorSys.TryOpen(pinionDoor, user: outsider), Is.False);
            Assert.That(damageSys.GetPositiveDamage((outsider, outsiderDmg)).GetTotal().Float(), Is.EqualTo(dmgAfterFirst));
            Assert.That(status.TryGetTime(outsider, SharedStunSystem.StunId, out var cooldownStun), Is.True);
            Assert.That(cooldownStun.EndEffectTime, Is.EqualTo(stunTime.EndEffectTime));
            Assert.That(em.GetComponent<Robust.Shared.Physics.Components.PhysicsComponent>(outsider).LinearVelocity,
                Is.EqualTo(velocity));
            // В SS13 отдельного кулдауна кликов нет, а повторный bump ограничен секундой на моба.
            var cultDoors = server.System<CultDoorSystem>();
            Assert.That(cultDoors.TryReact((pinionDoor, null), outsider, isBump: true), Is.True);
            Assert.That(cultDoors.TryReact((pinionDoor, null), outsider, isBump: true), Is.False);
            var reaction = em.GetComponent<CultDoorComponent>(pinionDoor);
            Assert.That(reaction.ThrowRange, Is.EqualTo(5f));
            Assert.That(reaction.PrivateDenySound, Is.True);
            Assert.That(reaction.DenyPopup, Is.Null);

            // Рунический шлюз допускает свой культ и конструктов; CanOpen не наносит урон.
            Assert.That(doorSys.CanOpen(bloodDoor, user: bloodCultist), Is.True);
            Assert.That(doorSys.CanOpen(bloodDoor, user: construct), Is.True);
            Assert.That(doorSys.CanOpen(bloodDoor, user: builder1), Is.False);
            Assert.That(doorSys.CanOpen(pinionDoor, user: bloodCultist), Is.False);
            var bloodDamage = em.GetComponent<DamageableComponent>(bloodOutsider);
            var beforeBlood = damageSys.GetPositiveDamage((bloodOutsider, bloodDamage)).GetTotal().Float();
            Assert.That(doorSys.CanOpen(bloodDoor, user: bloodOutsider), Is.False);
            Assert.That(damageSys.GetPositiveDamage((bloodOutsider, bloodDamage)).GetTotal().Float(),
                Is.EqualTo(beforeBlood));
            Assert.That(doorSys.TryOpen(bloodDoor, user: bloodOutsider), Is.False);
            Assert.That(damageSys.GetPositiveDamage((bloodOutsider, bloodDamage)).GetTotal().Float() - beforeBlood,
                Is.Zero);
            Assert.That(server.System<SharedStunSystem>().IsParalyzed(bloodOutsider), Is.True);
            Assert.That(status.TryGetTime(bloodOutsider, SharedStunSystem.StunId, out var bloodStun), Is.True);
            Assert.That(bloodStun.EndEffectTime - server.ResolveDependency<IGameTiming>().CurTime, Is.EqualTo(TimeSpan.FromSeconds(4)));
            Assert.That(em.GetComponent<Robust.Shared.Physics.Components.PhysicsComponent>(bloodOutsider)
                .LinearVelocity.LengthSquared(), Is.GreaterThan(0f));
            // Повторный клик обновляет оглушение до четырёх секунд, не складывая длительность и не нанося урон.
            Assert.That(doorSys.TryOpen(bloodDoor, user: bloodOutsider), Is.False);
            Assert.That(damageSys.GetPositiveDamage((bloodOutsider, bloodDamage)).GetTotal().Float() - beforeBlood,
                Is.Zero);
            Assert.That(status.TryGetTime(bloodOutsider, SharedStunSystem.StunId, out var repeatedBloodStun), Is.True);
            Assert.That(repeatedBloodStun.EndEffectTime, Is.EqualTo(bloodStun.EndEffectTime));
            Assert.That(doorSys.TryOpen(bloodDoor, user: bloodCultist), Is.True);
        });

        await pair.RunSeconds(2.7f);

        await server.WaitAssertion(() =>
        {
            var outsiderDmg = em.GetComponent<DamageableComponent>(outsider);
            var dmgBeforeSecond = damageSys.GetPositiveDamage((outsider, outsiderDmg)).GetTotal().Float();
            var status = server.System<StatusEffectsSystem>();
            Assert.That(status.TryGetTime(outsider, SharedStunSystem.StunId, out _), Is.True);
            Assert.That(doorSys.TryOpen(pinionDoor, user: outsider), Is.False);
            Assert.That(damageSys.GetPositiveDamage((outsider, outsiderDmg)).GetTotal().Float(),
                Is.EqualTo(dmgBeforeSecond));
            Assert.That(status.TryGetTime(outsider, SharedStunSystem.StunId, out var repeatedStun), Is.True);
            Assert.That(repeatedStun.EndEffectTime - server.ResolveDependency<IGameTiming>().CurTime,
                Is.EqualTo(TimeSpan.FromSeconds(4)));
            Assert.That(doorSys.TryOpen(pinionDoor, user: builder1), Is.True);
            damageSys.NegativeVariance = previousNegativeVariance;
            damageSys.PositiveVariance = previousPositiveVariance;
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// Проверяет квоты RadialConstruction на карту (резервации, BUI при смене карты, разрушение) и флаги политики строительства.
    /// </summary>
    [Test]
    public async Task RadialConstructionQuotaAndPolicyTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var radial = server.System<RadialConstructionSystem>();
        var ui = server.System<ServerUserInterfaceSystem>();
        var destructible = server.System<SharedDestructibleSystem>();
        var first = await pair.CreateTestMap();
        var second = await pair.CreateTestMap();

        EntityUid source = default, user = default, scarab = default, structure = default;
        ProtoId<RadialStructureRecipePrototype> quotaOne = "SunriseTestQuotaOne";
        ProtoId<RadialStructureRecipePrototype> zeroQuota = "SunriseTestClockworkZeroQuota";
        ProtoId<RadialStructureRecipePrototype> areaRecipeId = "SunriseTestAlternateAreaRecipe";
        ProtoId<RadialStructureRecipePrototype> builderRecipeId = "SunriseTestAlternateBuilderRecipe";

        await server.WaitPost(() =>
        {
            ClockworkTestSetup.EnsureFloor(server.System<SharedMapSystem>(),
                server.ResolveDependency<ITileDefinitionManager>(), first.Grid, first.GridCoords, 3);
            user = em.SpawnEntity("MobHuman", first.GridCoords);
            scarab = em.SpawnEntity("SunriseMobCogscarab", first.GridCoords);

            // Резервации квот по целевой карте и освобождение.
            var zeroRecipe = server.ProtoMan.Index(zeroQuota);
            Assert.That(radial.CanConstruct(user, zeroRecipe, quiet: true), Is.False);
            Assert.That(radial.TryReserveConstruction(user, "SunriseCogscarabFabricator", second.GridCoords, out var r1), Is.True);
            using (r1)
            {
                Assert.That(radial.TryReserveConstruction(user, "SunriseCogscarabFabricator", second.GridCoords, out var r2), Is.True);
                using (r2)
                {
                    Assert.That(radial.TryReserveConstruction(user, "SunriseCogscarabFabricator", second.GridCoords, out _), Is.False);
                    Assert.That(radial.CanCompleteReservation(r1, first.GridCoords), Is.False);
                    Assert.That(radial.CanCompleteReservation(r1, second.GridCoords), Is.True);
                    var unfinished = em.SpawnEntity(null, second.GridCoords);
                    radial.TrackUnfinishedConstruction(r2, unfinished);
                    Assert.That(radial.CanCompleteReservation(r1, second.GridCoords), Is.False);
                }
            }
            Assert.That(radial.TryReserveConstruction(user, "SunriseCogscarabFabricator", second.GridCoords, out var r3), Is.True);
            r3.Dispose();

            // Политика requiresFreeClockworkArea и blockCogscarabBuilder.
            var areaRecipe = server.ProtoMan.Index(areaRecipeId);
            var builderRecipe = server.ProtoMan.Index(builderRecipeId);
            Assert.That(radial.CanConstruct(user, areaRecipe, quiet: true), Is.False);
            Assert.That(radial.CanConstruct(user, builderRecipe, quiet: true), Is.True);
            Assert.That(radial.CanConstruct(scarab, builderRecipe, quiet: true), Is.False);

            AddStationGrid(em, first.Grid);
            Assert.That(radial.CanConstruct(user, areaRecipe, quiet: true), Is.True);
            em.SpawnEntity("SunriseHeraldsBeacon", first.GridCoords);
            Assert.That(radial.CanConstruct(user, areaRecipe, quiet: true), Is.False);

            // Разрушение фабрикатора освобождает квоту 2-на-карту.
            server.System<SharedTransformSystem>().SetCoordinates(user, second.GridCoords);
            var fab1 = em.SpawnEntity("SunriseCogscarabFabricator", second.GridCoords);
            var fab2 = em.SpawnEntity("SunriseCogscarabFabricator", second.GridCoords);
            Assert.That(radial.CanConstructByConstructionId(user, "SunriseCogscarabFabricator", quiet: true), Is.False);
            destructible.DestroyEntity(fab1);
            em.DeleteEntity(fab2);
            server.System<SharedTransformSystem>().SetCoordinates(user, first.GridCoords);

            // Открытое BUI-меню отслеживает квоту при смене карты.
            source = em.SpawnEntity(null, new EntityCoordinates(user, Vector2.Zero));
            var builder = em.EnsureComponent<RadialBuilderMaterialComponent>(source);
            builder.Category = "ClockworkQuotaTest";
            ui.SetUi(source, RadialConstructionUiKey.Key, new InterfaceData("RadialConstructionBoundUserInterface"));
            Assert.That(radial.TryOpenMenu((source, builder), user), Is.True);
            structure = em.SpawnEntity("SunriseCogscarabFabricator", first.GridCoords);
        });

        await pair.RunTicksSync(2);
        await server.WaitAssertion(() =>
        {
            Assert.That(ui.TryGetUiState<RadialConstructionBoundUserInterfaceState>(source, RadialConstructionUiKey.Key, out var state), Is.True);
            Assert.That(state!.PersonalLimitReachedRecipes[em.GetNetEntity(user)], Does.Contain(quotaOne));
        });

        await server.WaitPost(() => server.System<SharedTransformSystem>().SetCoordinates(structure, second.GridCoords));
        await pair.RunTicksSync(2);
        await server.WaitAssertion(() =>
        {
            ui.TryGetUiState<RadialConstructionBoundUserInterfaceState>(source, RadialConstructionUiKey.Key, out var state);
            Assert.That(state!.PersonalLimitReachedRecipes[em.GetNetEntity(user)], Does.Not.Contain(quotaOne));
        });

        await server.WaitPost(() => server.System<SharedTransformSystem>().SetCoordinates(user, second.GridCoords));
        await pair.RunTicksSync(2);
        await server.WaitAssertion(() =>
        {
            ui.TryGetUiState<RadialConstructionBoundUserInterfaceState>(source, RadialConstructionUiKey.Key, out var state);
            Assert.That(state!.PersonalLimitReachedRecipes[em.GetNetEntity(user)], Does.Contain(quotaOne));
        });

        await server.WaitPost(() => em.DeleteEntity(structure));
        await pair.RunTicksSync(2);
        await server.WaitAssertion(() =>
        {
            ui.TryGetUiState<RadialConstructionBoundUserInterfaceState>(source, RadialConstructionUiKey.Key, out var state);
            Assert.That(state!.PersonalLimitReachedRecipes[em.GetNetEntity(user)], Does.Not.Contain(quotaOne));
        });

        // Пул автоматически удаляет только последнюю карту; первая содержит активный маяк.
        await server.WaitPost(() => em.DeleteEntity(first.MapUid));
        await pair.CleanReturnAsync();
    }
}
