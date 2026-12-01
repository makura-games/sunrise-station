using Content.Shared._Sunrise.ClockworkCult.ItemEnchant;
using System.Linq;
using System.Numerics;
using Content.Server._Sunrise.ClockworkCult;
using Content.Server._Sunrise.ClockworkCult.Silicons;
using Content.Server._Sunrise.Silicons.Laws.Components;
using Content.Server.Roles;
using Content.Server.Silicons.Laws;
using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared._Sunrise.CollectiveMind;
using Content.Shared._Sunrise.ItemEnchant;
using Content.Shared._Sunrise.SunriseCCVars;
using Content.Shared.Access.Components;
using Content.Shared.Charges.Components;
using Content.Shared.Charges.Systems;
using Content.Shared.CombatMode;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.Emag.Components;
using Content.Shared.Emag.Systems;
using Content.Shared.Emp;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Inventory;
using Content.Shared.Jittering;
using Content.Shared.Lock;
using Content.Shared.Mind;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Components;
using Content.Shared.Silicons.Borgs;
using Content.Shared.Roles;
using Content.Shared.Silicons.Borgs.Components;
using Content.Shared.Silicons.Laws;
using Content.Shared.Silicons.Laws.Components;
using Content.Shared.Silicons.StationAi;
using Content.Shared.StatusEffectNew;
using Content.Shared.Storage.EntitySystems;
using Content.Shared.Stunnable;
using Content.Shared.Weapons.Melee;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Systems;
using Content.Shared.Wires;
using Robust.Client.GameObjects;
using Robust.Shared.Configuration;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Sunrise.ClockworkCult;

[TestFixture]
public sealed class ClockworkSiliconsAndMidasTest
{
    [TestCase(true, true, false)]
    [TestCase(true, true, true)]
    [TestCase(false, true, false)]
    public async Task ChassisSelectionRejectsWrongUiKeyOrActor(bool converted, bool wrongKey, bool wrongActor)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        await server.WaitAssertion(() =>
        {
            var em = server.EntMan;
            var borg = em.SpawnEntity("BorgChassisSelectable", map.GridCoords);
            var actor = wrongActor ? em.SpawnEntity("MobHuman", map.GridCoords) : borg;
            System.Enum key = wrongKey ? SiliconLawsUiKey.Key : BorgSwitchableTypeUiKey.SelectBorgType;
            var ui = server.System<SharedUserInterfaceSystem>();
            Assert.That(ui.TryOpenUi(borg, key, actor), Is.True);
            if (converted)
                em.EnsureComponent<ClockworkCultistComponent>(borg);
            ui.RaiseUiMessage(borg, key, new BorgSelectTypeMessage("engineering") { Actor = actor });
            Assert.That(em.GetComponent<BorgSwitchableTypeComponent>(borg).SelectedBorgType, Is.Null);
        });
        await pair.CleanReturnAsync();
    }

    [TestCase(false, false)]
    [TestCase(true, false)]
    [TestCase(false, true)]
    public async Task ChassisSelectionUsesBuiValidation(bool converted, bool closed)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        await server.WaitAssertion(() =>
        {
            var em = server.EntMan;
            var borg = em.SpawnEntity("BorgChassisSelectable", map.GridCoords);
            var ui = server.System<SharedUserInterfaceSystem>();
            Assert.That(ui.TryOpenUi(borg, BorgSwitchableTypeUiKey.SelectBorgType, borg), Is.True);
            if (converted)
                em.EnsureComponent<ClockworkCultistComponent>(borg);
            var message = new BorgSelectTypeMessage("engineering") { Actor = borg };
            var attempt = new BoundUserInterfaceMessageAttempt(borg, borg, BorgSwitchableTypeUiKey.SelectBorgType, message);
            em.EventBus.RaiseLocalEvent(borg, attempt);
            Assert.That(attempt.Cancelled, Is.EqualTo(converted));
            if (closed)
                ui.CloseUi(borg, BorgSwitchableTypeUiKey.SelectBorgType);
            ui.RaiseUiMessage(borg, BorgSwitchableTypeUiKey.SelectBorgType, message);
            Assert.That(em.GetComponent<BorgSwitchableTypeComponent>(borg).SelectedBorgType?.Id,
                Is.EqualTo(converted || closed ? null : "engineering"));
        });
        await pair.CleanReturnAsync();
    }

    private static readonly ProtoId<SiliconLawsetPrototype> RatvarLawsetId = "RatvarLawset";
    private static readonly ProtoId<CollectiveMindPrototype> ClockworkMindId = "ClockworkCult";
    private static readonly EntProtoId RainbowEffectId = "StatusEffectSeeingRainbow";

    [Test]
    public void BorgPresetsHaveIndependentModuleLists()
    {
        var first = ClockworkBorgPreset.Default;
        var second = ClockworkBorgPreset.Default;
        var expectedModules = second.Modules.ToArray();
        first.Modules.Clear();
        Assert.That(second.Modules, Is.EqualTo(expectedModules));
        Assert.That(ClockworkBorgPreset.Default.Modules, Is.EqualTo(expectedModules));

        var upgrade = new ClockworkBorgUpgradeComponent();
        var upgradePreset = upgrade.ToPreset();
        upgradePreset.Modules.Clear();
        Assert.That(upgrade.Modules, Is.EqualTo(expectedModules));
        Assert.That(upgrade.ToPreset().Modules, Is.EqualTo(expectedModules));

        var vessel = new ClockworkSoulVesselComponent();
        var vesselPreset = vessel.ToBorgPreset();
        vesselPreset.Modules.Clear();
        Assert.That(vessel.BorgModules, Is.EqualTo(expectedModules));
        Assert.That(vessel.ToBorgPreset().Modules, Is.EqualTo(expectedModules));
    }

    [Test]
    public async Task ClockworkBorgSpearPenetratesThirtyPercentOfArmor()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var config = server.ResolveDependency<IConfigurationManager>();
        var map = await pair.CreateTestMap();
        var coords = map.GridCoords;

        await server.WaitAssertion(() =>
        {
            var positiveVariance = config.GetCVar(SunriseCCVars.DamagePositiveVariance);
            var negativeVariance = config.GetCVar(SunriseCCVars.DamageNegativeVariance);
            try
            {
                config.SetCVar(SunriseCCVars.DamagePositiveVariance, 0f);
                config.SetCVar(SunriseCCVars.DamageNegativeVariance, 0f);
                var attacker = entMan.SpawnEntity("MobHuman", coords);
                var target = entMan.SpawnEntity("MobHuman", coords.Offset(new Vector2(0.75f, 0f)));
                var armor = entMan.SpawnEntity("ClothingOuterArmorBasic", coords);
                var spear = entMan.SpawnEntity("SunriseClockworkBorgSpear", coords);
                var meleeWeapon = entMan.GetComponent<MeleeWeaponComponent>(spear);

                Assert.That(server.System<InventorySystem>().TryEquip(target, armor, "outerClothing", force: true), Is.True);
                server.System<SharedCombatModeSystem>().SetInCombatMode(attacker, true);
                Assert.That(server.System<SharedMeleeWeaponSystem>().AttemptLightAttack(attacker, spear, meleeWeapon, target), Is.True);

                // Бронежилет поглощает 30 % урона, копьё пробивает 30 % этого поглощения.
                var damageable = entMan.GetComponent<DamageableComponent>(target);
                var damage = server.System<DamageableSystem>().GetPositiveDamage((target, damageable));
                Assert.That(damage.DamageDict["Piercing"].Float(), Is.EqualTo(19.75f).Within(0.02f));
            }
            finally
            {
                config.SetCVar(SunriseCCVars.DamagePositiveVariance, positiveVariance);
                config.SetCVar(SunriseCCVars.DamageNegativeVariance, negativeVariance);
            }
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task RatvarLawsEmagProtectionAndSlabPanelToggleTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var server = pair.Server;
        var client = pair.Client;
        var entMan = server.EntMan;
        var clientEntMan = client.EntMan;
        var cultistSys = server.System<ClockworkCultistSystem>();
        var lawSys = server.System<SiliconLawSystem>();
        var emagSys = server.System<EmagSystem>();
        var chargesSys = server.System<SharedChargesSystem>();
        var wiresSys = server.System<SharedWiresSystem>();
        var lockSys = server.System<LockSystem>();
        var containerSys = server.System<SharedContainerSystem>();
        var mindSys = server.System<SharedMindSystem>();
        var handsSys = server.System<SharedHandsSystem>();
        var enchantSys = server.System<ClockworkItemEnchantSystem>();
        var interactSys = server.System<SharedInteractionSystem>();
        var mobStateSys = server.System<MobStateSystem>();

        var mapData = await pair.CreateTestMap();
        var coords = mapData.GridCoords;

        EntityUid borg = default;
        EntityUid derelictBorg = default;

        await server.WaitAssertion(() =>
        {
            // 1. Проверка 4 законов RatvarLawset (order 0..3)
            var lawset = lawSys.GetLawset(RatvarLawsetId);
            Assert.That(lawset.Laws.Count, Is.EqualTo(4));
            Assert.That(lawset.Laws.Select(l => l.Order).SequenceEqual([0, 1, 2, 3]), Is.True);

            // 2. Апгрейд борга через SunriseBorgUpgradeClockwork
            var cultist = entMan.SpawnEntity("MobHuman", coords);
            server.PlayerMan.SetAttachedEntity(pair.Player!, cultist);
            Assert.That(cultistSys.TryConvertCultist(cultist, giveConversionItem: false), Is.True);

            var nonCultist = entMan.SpawnEntity("MobHuman", coords.Offset(new Vector2(1f, 0f)));
            borg = entMan.SpawnEntity("BorgChassisGeneric", coords);

            // Отказ при закрытой техпанели
            var upgradeClosed = entMan.SpawnEntity("SunriseBorgUpgradeClockwork", coords);
            interactSys.InteractUsing(cultist, upgradeClosed, borg, coords);
            Assert.That(entMan.IsQueuedForDeletion(upgradeClosed), Is.False);
            Assert.That(entMan.HasComponent<ClockworkBorgComponent>(borg), Is.False);
            Assert.That(entMan.HasComponent<ClockworkCultistComponent>(borg), Is.False);

            // Отказ на мёртвом киборге даже с открытой панелью
            var deadBorg = entMan.SpawnEntity("BorgChassisGeneric", coords.Offset(new Vector2(-1f, 0f)));
            lockSys.Unlock(deadBorg, cultist);
            var deadPanel = entMan.GetComponent<WiresPanelComponent>(deadBorg);
            wiresSys.TogglePanel(deadBorg, deadPanel, true, cultist);
            mobStateSys.ChangeMobState(deadBorg, MobState.Dead);
            interactSys.InteractUsing(cultist, upgradeClosed, deadBorg, coords);
            Assert.That(entMan.IsQueuedForDeletion(upgradeClosed), Is.False);
            Assert.That(entMan.HasComponent<ClockworkBorgComponent>(deadBorg), Is.False);
            entMan.QueueDeleteEntity(upgradeClosed);
            entMan.QueueDeleteEntity(deadBorg);

            // Открываем панель заранее, чтобы проверить её автоматическое закрытие и запирание
            lockSys.Unlock(borg, cultist);
            var panel = entMan.GetComponent<WiresPanelComponent>(borg);
            wiresSys.TogglePanel(borg, panel, true, cultist);
            Assert.That(panel.Open, Is.True);

            // Апгрейд не работает на Cogscarab
            var scarab = entMan.SpawnEntity("SunriseMobCogscarab", coords);
            var upgradeForScarab = entMan.SpawnEntity("SunriseBorgUpgradeClockwork", coords);
            interactSys.InteractUsing(cultist, upgradeForScarab, scarab, coords);
            Assert.That(entMan.IsQueuedForDeletion(upgradeForScarab), Is.False);

            // Апгрейд на обычного киборга
            var upgrade = entMan.SpawnEntity("SunriseBorgUpgradeClockwork", coords);
            interactSys.InteractUsing(cultist, upgrade, borg, coords);

            Assert.That(entMan.IsQueuedForDeletion(upgrade), Is.True);
            Assert.That(panel.Open, Is.False);
            Assert.That(entMan.GetComponent<LockComponent>(borg).Locked, Is.True);
            Assert.That(entMan.HasComponent<ClockworkCultistComponent>(borg), Is.True);
            Assert.That(entMan.HasComponent<BlockLawChangeComponent>(borg), Is.True);
            Assert.That(entMan.HasComponent<ClockworkBorgComponent>(borg), Is.True);
            Assert.That(entMan.HasComponent<SpriteMovementComponent>(borg), Is.True);
            Assert.That(enchantSys.CanToggleMidasAura(borg, quiet: true), Is.False);
            Assert.That(enchantSys.CanToggleMidasAura(scarab, quiet: true), Is.False);
            Assert.That(enchantSys.CanPrepareMagic(scarab, quiet: true), Is.False);

            var borgSpeed = entMan.GetComponent<MovementSpeedModifierComponent>(borg);
            Assert.That(borgSpeed.BaseWalkSpeed, Is.EqualTo(2.5f));
            Assert.That(borgSpeed.BaseSprintSpeed, Is.EqualTo(4.5f));

            var borgLaws = lawSys.GetLaws(borg);
            Assert.That(borgLaws.Laws.Count, Is.EqualTo(4));
            Assert.That(borgLaws.Laws[0].LawString, Is.EqualTo("ratvar-law-0"));

            // Проверка четырёх модулей Латунника, включая боевой модуль с плитой и копьём
            var chassis = entMan.GetComponent<BorgChassisComponent>(borg);
            Assert.That(chassis.ModuleContainer.ContainedEntities.Count, Is.EqualTo(4));
            var moduleProtoIds = chassis.ModuleContainer.ContainedEntities
                .Select(m => entMan.GetComponent<MetaDataComponent>(m).EntityPrototype?.ID)
                .ToHashSet();
            Assert.That(moduleProtoIds, Does.Contain("SunriseBorgModuleClockworkCombat"));
            Assert.That(moduleProtoIds, Does.Contain("SunriseBorgModuleClockworkTools"));
            Assert.That(moduleProtoIds, Does.Contain("SunriseBorgModuleClockworkBrass"));
            Assert.That(moduleProtoIds, Does.Contain("SunriseBorgModuleClockworkGripper"));

            var combatModule = chassis.ModuleContainer.ContainedEntities
                .First(m => entMan.GetComponent<MetaDataComponent>(m).EntityPrototype?.ID == "SunriseBorgModuleClockworkCombat");
            var itemModule = entMan.GetComponent<ItemBorgModuleComponent>(combatModule);
            Assert.That(itemModule.Hands.Any(h => h.Item?.Id == "SunriseClockworkSlab"), Is.True);
            Assert.That(itemModule.Hands.Any(h => h.Item?.Id == "SunriseClockworkBorgSpear"), Is.True);

            var testSpear = entMan.SpawnEntity("SunriseClockworkBorgSpear", coords);
            Assert.That(entMan.HasComponent<EnchantableItemComponent>(testSpear), Is.True);
            var enchantableSpear = entMan.GetComponent<EnchantableItemComponent>(testSpear);
            Assert.That(enchantableSpear.AllowedEnchants?.Select(enchant => enchant.Id), Is.EquivalentTo(new[]
            {
                "ClockworkEnchantSpearConfuse",
                "ClockworkEnchantSpearDisable",
            }));

            // 3. Защита от Emag (сохранение зарядов, AccessLists, LawsetEmag и защита от IonStormLawsEvent)
            var emag = entMan.SpawnEntity("Emag", coords);
            var emagChargesBefore = chargesSys.GetCurrentCharges((emag, entMan.GetComponent<LimitedChargesComponent>(emag)));
            var accessCountBefore = entMan.GetComponent<AccessReaderComponent>(borg).AccessLists.Count;
            Assert.That(accessCountBefore, Is.GreaterThan(0));

            Assert.That(emagSys.TryEmagEffect(emag, nonCultist, borg), Is.False);
            Assert.That(chargesSys.GetCurrentCharges((emag, entMan.GetComponent<LimitedChargesComponent>(emag))), Is.EqualTo(emagChargesBefore));
            Assert.That(entMan.GetComponent<AccessReaderComponent>(borg).AccessLists.Count, Is.EqualTo(accessCountBefore));
            Assert.That(entMan.HasComponent<EmaggedComponent>(borg), Is.False);
            Assert.That(entMan.GetComponent<LockComponent>(borg).Locked, Is.True);
            Assert.That(lawSys.GetLaws(borg).Laws.Count, Is.EqualTo(4));

            var freeMag = entMan.SpawnEntity("EmagFREE", coords);
            var freeMagChargesBefore = chargesSys.GetCurrentCharges((freeMag, entMan.GetComponent<LimitedChargesComponent>(freeMag)));
            Assert.That(emagSys.TryEmagEffect(freeMag, nonCultist, borg), Is.False);
            Assert.That(chargesSys.GetCurrentCharges((freeMag, entMan.GetComponent<LimitedChargesComponent>(freeMag))), Is.EqualTo(freeMagChargesBefore));
            Assert.That(lawSys.GetLaws(borg).Laws[0].LawString, Is.EqualTo("ratvar-law-0"));

            var ionEv = new IonStormLawsEvent(lawSys.GetLawset("Crewsimov"));
            entMan.EventBus.RaiseLocalEvent(borg, ref ionEv);
            Assert.That(lawSys.GetLaws(borg).Laws[0].LawString, Is.EqualTo("ratvar-law-0"));

            // 4. Переключение замка панели незачарованной плитой (союзный культист, target != user, не зачарована, не Cogscarab)
            var slab = entMan.SpawnEntity("SunriseClockworkSlab", coords);
            interactSys.InteractUsing(nonCultist, slab, borg, coords);
            Assert.That(entMan.GetComponent<LockComponent>(borg).Locked, Is.True);

            interactSys.InteractUsing(cultist, slab, borg, coords);
            Assert.That(entMan.GetComponent<LockComponent>(borg).Locked, Is.False);

            // Открываем панель и проверяем, что запирание плитой также закрывает панель проводов
            wiresSys.TogglePanel(borg, panel, true, cultist);
            Assert.That(panel.Open, Is.True);

            interactSys.InteractUsing(cultist, slab, borg, coords);
            Assert.That(entMan.GetComponent<LockComponent>(borg).Locked, Is.True);
            Assert.That(panel.Open, Is.False);

            // Отказ при target == user, на Cogscarab и при зачарованной плите
            interactSys.InteractUsing(borg, slab, borg, coords);
            Assert.That(entMan.GetComponent<LockComponent>(borg).Locked, Is.True);

            var enchantedSlab = entMan.SpawnEntity("SunriseClockworkSlab", coords);
            Assert.That(handsSys.TryPickupAnyHand(cultist, enchantedSlab), Is.True);
            Assert.That(enchantSys.TryApplyEnchant(enchantedSlab, "ClockworkEnchantSlabStun", cultist), Is.True);
            interactSys.InteractUsing(cultist, enchantedSlab, borg, coords);
            Assert.That(entMan.GetComponent<LockComponent>(borg).Locked, Is.True);

            // Заодно апгрейдим JanitorBorgChassisDerelict (имеет исходный SpriteMovementComponent и строковый слой "light")
            derelictBorg = entMan.SpawnEntity("JanitorBorgChassisDerelict", coords.Offset(new Vector2(2f, 0f)));
            lockSys.Unlock(derelictBorg, cultist);
            wiresSys.TogglePanel(derelictBorg, entMan.GetComponent<WiresPanelComponent>(derelictBorg), true, cultist);
            var derelictUpgrade = entMan.SpawnEntity("SunriseBorgUpgradeClockwork", coords);
            interactSys.InteractUsing(cultist, derelictUpgrade, derelictBorg, coords);
            Assert.That(entMan.HasComponent<ClockworkBorgComponent>(derelictBorg), Is.True);
            Assert.That(entMan.GetComponent<WiresPanelComponent>(derelictBorg).Open, Is.False);
            Assert.That(entMan.GetComponent<LockComponent>(derelictBorg).Locked, Is.True);

            // Вставляем мозг в derelictBorg, чтобы спровоцировать BorgSystem.OnInserted на клиенте
            var derelictBrain = entMan.SpawnEntity("PositronicBrain", coords);
            var (dMind, _) = mindSys.CreateMind(null, "Derelict Brain");
            mindSys.TransferTo(dMind, derelictBrain, ghostCheckOverride: true);
            lockSys.Unlock(derelictBorg, cultist);
            wiresSys.TogglePanel(derelictBorg, entMan.GetComponent<WiresPanelComponent>(derelictBorg), true, cultist);
            containerSys.Insert(derelictBrain, entMan.GetComponent<BorgChassisComponent>(derelictBorg).BrainContainer);
        });

        await pair.RunTicksSync(5);

        await client.WaitAssertion(() =>
        {
            var clientSprite = client.System<SpriteSystem>();
            foreach (var serverUid in new[] { borg, derelictBorg })
            {
                var clientUid = clientEntMan.GetEntity(entMan.GetNetEntity(serverUid));
                Assert.That(clientEntMan.TryGetComponent<SpriteMovementComponent>(clientUid, out var moveComp), Is.True);
                Assert.That(moveComp!.NoMovementLayers["clockwork-movement"].State, Is.EqualTo("cyborg"));
                Assert.That(moveComp.MovementLayers["clockwork-movement"].State, Is.EqualTo("cyborg_moving"));
                Assert.That(moveComp.NoMovementLayers["clockwork-movement"].RsiPath, Does.Contain("clockwork_mobs.rsi"));

                var sprite = clientEntMan.GetComponent<SpriteComponent>(clientUid);
                if (clientSprite.TryGetLayer((clientUid, sprite), BorgVisualLayers.Light, out var lightLayer, false))
                    Assert.That(lightLayer.Visible, Is.False);
                if (clientSprite.TryGetLayer((clientUid, sprite), "light", out var strLightLayer, false))
                    Assert.That(strLightLayer.Visible, Is.False);
            }
        });

        await pair.CleanReturnAsync();
    }

    [TestCase("ClockworkEnchantSpearConfuse")]
    [TestCase("ClockworkEnchantSpearDisable")]
    public async Task IntegratedSpearConsumesEnchantOnHit(string enchant)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var borgSys = server.System<SharedBorgSystem>();
        var map = await pair.CreateTestMap();
        var coords = map.GridCoords;

        await server.WaitAssertion(() =>
        {
            var borg = entMan.SpawnEntity("BorgChassisGeneric", coords);
            var targetCoords = coords.Offset(new Vector2(0.75f, 0f));
            var target = entMan.SpawnEntity("MobHuman", targetCoords);
            var headset = entMan.SpawnEntity("ClothingHeadsetGrey", targetCoords);
            var chassis = entMan.GetComponent<BorgChassisComponent>(borg);
            Assert.That(server.System<ClockworkBorgUpgradeSystem>().TryConvertBorgFull((borg, chassis)), Is.True);
            borgSys.SetActive((borg, chassis), true);

            var combatModule = chassis.ModuleContainer.ContainedEntities
                .Single(module => entMan.GetComponent<MetaDataComponent>(module).EntityPrototype?.ID == "SunriseBorgModuleClockworkCombat");
            borgSys.SelectModule((borg, chassis), combatModule);
            var hands = server.System<SharedHandsSystem>();
            Assert.That(hands.TryGetHeldItem(borg, $"{entMan.GetNetEntity(combatModule)}-hand-1", out var integratedSpear), Is.True);
            var spear = integratedSpear!.Value;
            var enchantable = entMan.GetComponent<EnchantableItemComponent>(spear);
            Assert.That(server.System<ClockworkItemEnchantSystem>().TryApplyEnchant((spear, enchantable), enchant, borg), Is.True);

            server.System<SharedCombatModeSystem>().SetInCombatMode(borg, true);
            Assert.That(server.System<SharedMeleeWeaponSystem>().AttemptLightAttack(borg, spear, entMan.GetComponent<MeleeWeaponComponent>(spear), target), Is.True);

            Assert.That(server.System<StatusEffectsSystem>().HasStatusEffect(target, RainbowEffectId),
                Is.EqualTo(enchant == "ClockworkEnchantSpearConfuse"));
            Assert.That(entMan.HasComponent<EmpDisabledComponent>(headset), Is.EqualTo(enchant == "ClockworkEnchantSpearDisable"));
            Assert.That(entMan.HasComponent<ActiveItemEnchantComponent>(spear), Is.False);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task SoulVesselBorgAssemblyAndDisassemblyCleanupTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var cultistSys = server.System<ClockworkCultistSystem>();
        var mindSys = server.System<SharedMindSystem>();
        var rolesSys = server.System<SharedRoleSystem>();
        var wiresSys = server.System<SharedWiresSystem>();
        var lockSys = server.System<LockSystem>();
        var containerSys = server.System<SharedContainerSystem>();
        var statusSys = server.System<StatusEffectsSystem>();
        var damageSys = server.System<DamageableSystem>();
        var interactSys = server.System<SharedInteractionSystem>();
        var mobStateSys = server.System<MobStateSystem>();

        var mapData = await pair.CreateTestMap();
        var coords = mapData.GridCoords;

        await server.WaitAssertion(() =>
        {
            var cultist = entMan.SpawnEntity("MobHuman", coords);
            server.PlayerMan.SetAttachedEntity(pair.Player!, cultist);
            Assert.That(cultistSys.TryConvertCultist(cultist, giveConversionItem: false), Is.True);

            var nonCultist = entMan.SpawnEntity("MobHuman", coords.Offset(new Vector2(1f, 0f)));
            var borg = entMan.SpawnEntity("BorgChassisGeneric", coords);
            var chassis = entMan.GetComponent<BorgChassisComponent>(borg);
            lockSys.Unlock(borg, cultist);
            wiresSys.TogglePanel(borg, entMan.GetComponent<WiresPanelComponent>(borg), true, cultist);

            var emptyVessel = entMan.SpawnEntity("SunriseSoulVessel", coords);

            // Не-культист не может вставить сосуд и получает конфуз + тряску
            interactSys.InteractUsing(nonCultist, emptyVessel, borg, coords);
            Assert.That(chassis.BrainEntity, Is.Null);
            Assert.That(statusSys.HasStatusEffect(nonCultist, RainbowEffectId), Is.True);
            Assert.That(entMan.HasComponent<JitteringComponent>(nonCultist), Is.True);

            // Культист не может вставить пустой сосуд без Mind
            interactSys.InteractUsing(cultist, emptyVessel, borg, coords);
            Assert.That(chassis.BrainEntity, Is.Null);

            // Заполненный сосуд превращает шасси в Латунника
            var filledVessel = entMan.SpawnEntity("SunriseSoulVessel", coords);
            var (vesselMind, _) = mindSys.CreateMind(null, "Vessel Soul");
            mindSys.TransferTo(vesselMind, filledVessel, ghostCheckOverride: true);

            interactSys.InteractUsing(cultist, filledVessel, borg, coords);
            Assert.That(chassis.BrainEntity, Is.EqualTo(filledVessel));
            Assert.That(entMan.HasComponent<ClockworkCultistComponent>(borg), Is.True);
            Assert.That(entMan.HasComponent<ClockworkBorgComponent>(borg), Is.True);
            Assert.That(entMan.HasComponent<BlockLawChangeComponent>(borg), Is.True);
            Assert.That(chassis.ModuleContainer.ContainedEntities.Count, Is.EqualTo(4));
            Assert.That(rolesSys.MindHasRole<ClockworkCultistRoleComponent>(vesselMind), Is.True);

            // Клик не-культистом по уже занятому шасси не вешает повторно наказание
            var nonCultist2 = entMan.SpawnEntity("MobHuman", coords.Offset(new Vector2(-1f, 0f)));
            interactSys.InteractUsing(nonCultist2, emptyVessel, borg, coords);
            Assert.That(statusSys.HasStatusEffect(nonCultist2, RainbowEffectId), Is.False);
            Assert.That(entMan.HasComponent<JitteringComponent>(nonCultist2), Is.False);

            // При извлечении SunriseSoulVessel культ и роль на сосуде сохраняются
            containerSys.Remove(filledVessel, chassis.BrainContainer, force: true);
            Assert.That(entMan.HasComponent<ClockworkCultistComponent>(filledVessel), Is.True);
            Assert.That(rolesSys.MindHasRole<ClockworkCultistRoleComponent>(vesselMind), Is.True);

            // В уже латунное шасси (ClockworkBorgComponent) вставляем новый обычный мозг -> роль и культ синхронизируются
            var newBrain = entMan.SpawnEntity("PositronicBrain", coords);
            var (newBrainMind, _) = mindSys.CreateMind(null, "New Brain");
            mindSys.TransferTo(newBrainMind, newBrain, ghostCheckOverride: true);
            containerSys.Insert(newBrain, chassis.BrainContainer);
            Assert.That(entMan.HasComponent<ClockworkCultistComponent>(borg), Is.True);
            Assert.That(rolesSys.MindHasRole<ClockworkCultistRoleComponent>(newBrainMind), Is.True);

            // Полный апгрейд меняет MMI на сосуд, сохраняя разум в шасси до извлечения
            var regularBorg = entMan.SpawnEntity("BorgChassisGeneric", coords);
            var regChassis = entMan.GetComponent<BorgChassisComponent>(regularBorg);
            lockSys.Unlock(regularBorg, cultist);
            wiresSys.TogglePanel(regularBorg, entMan.GetComponent<WiresPanelComponent>(regularBorg), true, cultist);

            var mmi = entMan.SpawnEntity("MMI", coords);
            var (regMind, _) = mindSys.CreateMind(null, "Regular Brain");
            mindSys.TransferTo(regMind, mmi, ghostCheckOverride: true);
            Assert.That(containerSys.Insert(mmi, regChassis.BrainContainer), Is.True);

            var regUpgrade = entMan.SpawnEntity("SunriseBorgUpgradeClockwork", coords);
            interactSys.InteractUsing(cultist, regUpgrade, regularBorg, coords);
            Assert.That(entMan.HasComponent<ClockworkCultistComponent>(regularBorg), Is.True);
            Assert.That(rolesSys.MindHasRole<ClockworkCultistRoleComponent>(regMind), Is.True);
            Assert.That(regChassis.BrainEntity, Is.Not.Null.And.Not.EqualTo(mmi));
            var replacementVessel = regChassis.BrainEntity!.Value;
            Assert.That(entMan.GetComponent<MetaDataComponent>(replacementVessel).EntityPrototype?.ID, Is.EqualTo("SunriseSoulVessel"));
            Assert.That(entMan.IsQueuedForDeletion(mmi), Is.True);
            Assert.That(mindSys.TryGetMind(regularBorg, out var chassisMind, out _), Is.True);
            Assert.That(chassisMind, Is.EqualTo(regMind));

            Assert.That(containerSys.Remove(replacementVessel, regChassis.BrainContainer, force: true), Is.True);
            Assert.That(mindSys.TryGetMind(replacementVessel, out var extractedMind, out _), Is.True);
            Assert.That(extractedMind, Is.EqualTo(regMind));
            Assert.That(entMan.HasComponent<ClockworkCultistComponent>(replacementVessel), Is.True);
            Assert.That(rolesSys.MindHasRole<ClockworkCultistRoleComponent>(regMind), Is.True);

            // Гибель обращённого борга с обычным мозгом внутри также снимает культ и роль
            var posibrain = entMan.SpawnEntity("PositronicBrain", coords);
            mindSys.TransferTo(regMind, posibrain, ghostCheckOverride: true);
            containerSys.Insert(posibrain, regChassis.BrainContainer);
            Assert.That(rolesSys.MindHasRole<ClockworkCultistRoleComponent>(regMind), Is.True);
            damageSys.TryChangeDamage(regularBorg, new DamageSpecifier { DamageDict = { ["Blunt"] = 400 } }, ignoreResistances: true, ignoreVariance: true);
            Assert.That(entMan.HasComponent<ClockworkCultistComponent>(regularBorg), Is.False);
            Assert.That(entMan.HasComponent<ClockworkCultistComponent>(posibrain), Is.False);
            Assert.That(rolesSys.MindHasRole<ClockworkCultistRoleComponent>(regMind), Is.False);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task FullConversionSpillsCarriedModuleItems()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings());
        var server = pair.Server;
        var entMan = server.EntMan;
        var borgSys = server.System<SharedBorgSystem>();
        var upgradeSys = server.System<ClockworkBorgUpgradeSystem>();
        var handsSys = server.System<SharedHandsSystem>();
        var containerSys = server.System<SharedContainerSystem>();
        var slotsSys = server.System<ItemSlotsSystem>();
        var storageSys = server.System<SharedStorageSystem>();
        var gunSys = server.System<SharedGunSystem>();
        var transformSys = server.System<SharedTransformSystem>();
        var mapData = await pair.CreateTestMap();
        var coords = mapData.GridCoords;

        await server.WaitAssertion(() =>
        {
            var borg = entMan.SpawnEntity("BorgChassisGeneric", coords);
            var chassis = entMan.GetComponent<BorgChassisComponent>(borg);
            var storedModule = entMan.SpawnEntity("BorgModuleConstruction", coords);
            var heldModule = entMan.SpawnEntity("BorgModuleCable", coords);
            var miningModule = entMan.SpawnEntity("BorgModuleMining", coords);
            var combatModule = entMan.SpawnEntity("BorgModuleAdvancedCombat", coords);
            var sheet = entMan.SpawnEntity("SheetSteel1", coords);
            var ore = entMan.SpawnEntity("SteelOre1", coords);
            var cartridge = entMan.SpawnEntity("CartridgeRifleAP", coords);

            borgSys.SetActive((borg, chassis), true);
            borgSys.InsertModule((borg, chassis), storedModule);
            borgSys.InsertModule((borg, chassis), heldModule);
            borgSys.InsertModule((borg, chassis), miningModule);
            borgSys.InsertModule((borg, chassis), combatModule);
            borgSys.SelectModule((borg, chassis), storedModule);
            Assert.That(handsSys.TryPickup(borg, sheet, $"{entMan.GetNetEntity(storedModule)}-hand-0", animate: false), Is.True);
            borgSys.SelectModule((borg, chassis), miningModule);
            Assert.That(handsSys.TryGetHeldItem(borg, $"{entMan.GetNetEntity(miningModule)}-hand-3", out var oreBag), Is.True);
            Assert.That(storageSys.Insert(oreBag!.Value, ore, out _), Is.True);
            borgSys.SelectModule((borg, chassis), combatModule);
            Assert.That(handsSys.TryGetHeldItem(borg, $"{entMan.GetNetEntity(combatModule)}-hand-1", out var rifle), Is.True);
            var ammoProvider = entMan.GetComponent<BallisticAmmoProviderComponent>(rifle!.Value);
            gunSys.SetBallisticUnspawned((rifle.Value, ammoProvider), ammoProvider.Capacity - 1);
            Assert.That(gunSys.TryBallisticInsert((rifle.Value, ammoProvider), cartridge, borg), Is.True);
            Assert.That(handsSys.TryGetHeldItem(borg, $"{entMan.GetNetEntity(combatModule)}-hand-3", out var projector), Is.True);
            var integratedCell = slotsSys.GetItemOrNull(projector!.Value, "cell_slot");
            Assert.That(integratedCell, Is.Not.Null);
            borgSys.SelectModule((borg, chassis), heldModule);
            Assert.That(containerSys.TryGetContainingContainer(sheet, out var sheetContainer), Is.True);
            Assert.That(sheetContainer?.Owner, Is.EqualTo(storedModule));
            Assert.That(handsSys.TryGetActiveItem(borg, out var heldCable), Is.True);

            Assert.That(upgradeSys.TryConvertBorgFull((borg, chassis)), Is.True);

            Assert.That(entMan.IsQueuedForDeletion(storedModule), Is.True);
            Assert.That(entMan.IsQueuedForDeletion(heldModule), Is.True);
            Assert.That(entMan.IsQueuedForDeletion(miningModule), Is.True);
            Assert.That(entMan.IsQueuedForDeletion(combatModule), Is.True);
            Assert.That(containerSys.TryGetContainingContainer(oreBag.Value, out var bagContainer), Is.True);
            Assert.That(bagContainer?.Owner, Is.EqualTo(miningModule));
            Assert.That(slotsSys.GetItemOrNull(projector.Value, "cell_slot"), Is.EqualTo(integratedCell));
            foreach (var item in new[] { sheet, heldCable!.Value, ore, cartridge })
            {
                Assert.That(entMan.IsQueuedForDeletion(item), Is.False);
                Assert.That(containerSys.TryGetContainingContainer(item, out _), Is.False);
                Assert.That(transformSys.GetMapCoordinates(item), Is.EqualTo(transformSys.GetMapCoordinates(borg)));
            }
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task MidasTouchCyborgConversionTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var cultistSys = server.System<ClockworkCultistSystem>();
        var lawSys = server.System<SiliconLawSystem>();
        var containerSys = server.System<SharedContainerSystem>();
        var mindSys = server.System<SharedMindSystem>();
        var handsSys = server.System<SharedHandsSystem>();
        var interactSys = server.System<SharedInteractionSystem>();
        var lockSys = server.System<LockSystem>();
        var wiresSys = server.System<SharedWiresSystem>();

        var mapData = await pair.CreateTestMap();
        var coords = mapData.GridCoords;

        EntityUid cultist = default;
        EntityUid midasBorg = default;
        EntityUid borgAura = default;
        EntityUid weakBrain = default;

        await server.WaitAssertion(() =>
        {
            cultist = entMan.SpawnEntity("MobHuman", coords);
            Assert.That(cultistSys.TryConvertCultist(cultist, giveConversionItem: false), Is.True);

            midasBorg = entMan.SpawnEntity("BorgChassisGeneric", coords.Offset(new Vector2(1f, 0f)));
            weakBrain = entMan.SpawnEntity("PositronicBrain", coords);
            var (weakMind, _) = mindSys.CreateMind(null, "Weak Borg");
            mindSys.TransferTo(weakMind, weakBrain, ghostCheckOverride: true);
            lockSys.Unlock(midasBorg, cultist);
            wiresSys.TogglePanel(midasBorg, entMan.GetComponent<WiresPanelComponent>(midasBorg), true, cultist);
            containerSys.Insert(weakBrain, entMan.GetComponent<BorgChassisComponent>(midasBorg).BrainContainer);

            borgAura = entMan.SpawnEntity("SunriseTouchSpellMidas", coords);
            Assert.That(handsSys.TryPickupAnyHand(cultist, borgAura), Is.True);
            interactSys.InteractUsing(cultist, borgAura, midasBorg, entMan.GetComponent<TransformComponent>(midasBorg).Coordinates);
            Assert.That(entMan.HasComponent<ClockworkCultistComponent>(midasBorg), Is.False);
        });

        await pair.RunSeconds(3.0f);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<ClockworkCultistComponent>(midasBorg), Is.False);
            Assert.That(entMan.IsQueuedForDeletion(borgAura), Is.False);
        });

        await pair.RunSeconds(6.5f);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.Deleted(borgAura), Is.True);
            Assert.That(entMan.HasComponent<ClockworkCultistComponent>(midasBorg), Is.True);
            Assert.That(entMan.HasComponent<BlockLawChangeComponent>(midasBorg), Is.True);
            Assert.That(entMan.HasComponent<ClockworkBorgComponent>(midasBorg), Is.False);
            Assert.That(lawSys.GetLaws(midasBorg).Laws.Count, Is.EqualTo(4));
            Assert.That(entMan.HasComponent<StunnedComponent>(midasBorg) || entMan.HasComponent<KnockedDownComponent>(midasBorg), Is.True);

            var weakChassis = entMan.GetComponent<BorgChassisComponent>(midasBorg);
            Assert.That(weakChassis.BrainEntity, Is.EqualTo(weakBrain));
            Assert.That(mindSys.TryGetMind(midasBorg, out var weakMind, out _), Is.True);
            containerSys.Remove(weakBrain, weakChassis.BrainContainer, force: true);
            Assert.That(entMan.HasComponent<ClockworkCultistComponent>(midasBorg), Is.False);
            Assert.That(entMan.HasComponent<BlockLawChangeComponent>(midasBorg), Is.False);
            Assert.That(entMan.HasComponent<ClockworkCultistComponent>(weakBrain), Is.False);
            Assert.That(mindSys.TryGetMind(weakBrain, out var weakExtractedMind, out _), Is.True);
            Assert.That(weakExtractedMind, Is.EqualTo(weakMind));
            Assert.That(server.System<SharedRoleSystem>().MindHasRole<ClockworkCultistRoleComponent>(weakExtractedMind), Is.False);

            var unspecBorg = entMan.SpawnEntity("BorgChassisSelectable", coords);
            var unspecChassis = entMan.GetComponent<BorgChassisComponent>(unspecBorg);
            var posibrain = entMan.SpawnEntity("PositronicBrain", coords);
            Assert.That(containerSys.Insert(posibrain, unspecChassis.BrainContainer), Is.True);
            var chassisUi = server.System<SharedUserInterfaceSystem>();
            Assert.That(chassisUi.TryOpenUi(unspecBorg, BorgSwitchableTypeUiKey.SelectBorgType, unspecBorg), Is.True);
            entMan.EventBus.RaiseEvent(EventSource.Local, new ConvertSiliconToClockworkEvent(unspecBorg, cultist));
            Assert.That(entMan.HasComponent<ClockworkCultistComponent>(unspecBorg), Is.True);
            Assert.That(entMan.GetComponent<BorgSwitchableTypeComponent>(unspecBorg).SelectedBorgType, Is.Null);

            var selectMsg = new BorgSelectTypeMessage("engineering")
            {
                Entity = entMan.GetNetEntity(unspecBorg),
                Actor = unspecBorg,
            };
            chassisUi.RaiseUiMessage(unspecBorg, BorgSwitchableTypeUiKey.SelectBorgType, selectMsg);
            Assert.That(entMan.GetComponent<BorgSwitchableTypeComponent>(unspecBorg).SelectedBorgType, Is.Null);
            Assert.That(entMan.HasComponent<ClockworkBorgComponent>(unspecBorg), Is.False);

            entMan.EventBus.RaiseLocalEvent(unspecBorg, new BorgToggleSelectTypeEvent { Performer = unspecBorg });
            Assert.That(entMan.HasComponent<ClockworkBorgComponent>(unspecBorg), Is.True);
            Assert.That(entMan.HasComponent<BorgSwitchableTypeComponent>(unspecBorg), Is.False);
            Assert.That(unspecChassis.ModuleContainer.ContainedEntities.Count, Is.EqualTo(4));
            Assert.That(unspecChassis.BrainEntity, Is.Not.Null.And.Not.EqualTo(posibrain));
            Assert.That(entMan.HasComponent<ClockworkSoulVesselComponent>(unspecChassis.BrainEntity!.Value), Is.True);
            Assert.That(entMan.IsQueuedForDeletion(posibrain), Is.True);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task MidasTouchStationAiAndCancelTest()
    {
        // Сценарий проверяет серверные состояния и не требует сериализации PVS для клиента.
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var cultistSys = server.System<ClockworkCultistSystem>();
        var enchantSys = server.System<ClockworkItemEnchantSystem>();
        var lawSys = server.System<SiliconLawSystem>();
        var emagSys = server.System<EmagSystem>();
        var chargesSys = server.System<SharedChargesSystem>();
        var containerSys = server.System<SharedContainerSystem>();
        var mobStateSys = server.System<MobStateSystem>();
        var mindSys = server.System<SharedMindSystem>();
        var handsSys = server.System<SharedHandsSystem>();
        var interactSys = server.System<SharedInteractionSystem>();
        var lookupSys = server.System<EntityLookupSystem>();
        var protoMan = server.ProtoMan;

        var mapData = await pair.CreateTestMap();
        var coords = mapData.GridCoords;

        EntityUid cultist = default;
        EntityUid aiCore = default;
        EntityUid aiBrain = default;
        EntityUid stationBorg = default;
        EntityUid deadBorg = default;
        EntityUid scarab = default;
        EntityUid syndieBorg = default;
        EntityUid derelictBorg = default;
        EntityUid xenoBorg = default;
        EntityUid aiAura = default;
        EntityUid cancelledBorg = default;
        EntityUid cancelledAura = default;

        await server.WaitAssertion(() =>
        {
            var mindProto = protoMan.Index(ClockworkMindId);
            var whisperEffect = mindProto.Effects.OfType<CollectiveMindWhisperEffect>().First();
            Assert.That(whisperEffect.SpeakerBlacklist?.Components?.Contains("StationAiHeld"), Is.True);

            cultist = entMan.SpawnEntity("MobHuman", coords);
            Assert.That(cultistSys.TryConvertCultist(cultist, giveConversionItem: false), Is.True);

            aiCore = entMan.SpawnEntity("PlayerStationAi", coords.Offset(new Vector2(0f, 1f)));
            aiBrain = entMan.SpawnEntity("StationAiBrain", coords);
            var (aiMind, _) = mindSys.CreateMind(null, "Station AI");
            mindSys.TransferTo(aiMind, aiBrain, ghostCheckOverride: true);
            var aiSlot = containerSys.GetContainer(aiCore, StationAiCoreComponent.Container);
            containerSys.Insert(aiBrain, aiSlot);

            stationBorg = entMan.SpawnEntity("BorgChassisGeneric", coords.Offset(new Vector2(2f, 0f)));
            deadBorg = entMan.SpawnEntity("BorgChassisGeneric", coords.Offset(new Vector2(2f, 1f)));
            mobStateSys.ChangeMobState(deadBorg, MobState.Dead);
            scarab = entMan.SpawnEntity("SunriseMobCogscarab", coords.Offset(new Vector2(2f, -1f)));
            syndieBorg = entMan.SpawnEntity("BorgChassisSyndicateAssault", coords.Offset(new Vector2(-2f, 0f)));
            derelictBorg = entMan.SpawnEntity("JanitorBorgChassisDerelict", coords.Offset(new Vector2(-2f, 1f)));
            xenoBorg = entMan.SpawnEntity("XenoborgEngi", coords.Offset(new Vector2(-2f, -1f)));

            aiAura = entMan.SpawnEntity("SunriseTouchSpellMidas", coords);
            Assert.That(handsSys.TryPickupAnyHand(cultist, aiAura), Is.True);
            interactSys.InteractUsing(cultist, aiAura, aiCore, entMan.GetComponent<TransformComponent>(aiCore).Coordinates);
        });

        await pair.RunSeconds(9.5f);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.Deleted(aiAura), Is.True);

            Assert.That(entMan.HasComponent<ClockworkCultistComponent>(aiCore), Is.False);
            Assert.That(entMan.HasComponent<SiliconLawProviderComponent>(aiCore), Is.False);
            Assert.That(entMan.HasComponent<ClockworkConvertedAiCoreComponent>(aiCore), Is.True);

            Assert.That(entMan.HasComponent<ClockworkCultistComponent>(aiBrain), Is.True);
            Assert.That(entMan.GetComponent<ClockworkCultistComponent>(aiBrain).PrepareMagicAction, Is.Null);
            Assert.That(entMan.HasComponent<BlockLawChangeComponent>(aiBrain), Is.True);
            Assert.That(lawSys.GetLaws(aiBrain).Laws.Count, Is.EqualTo(4));
            Assert.That(entMan.GetComponent<CollectiveMindComponent>(aiBrain).Minds, Does.Contain(ClockworkMindId));

            var emag = entMan.SpawnEntity("Emag", coords);
            var chargesBefore = chargesSys.GetCurrentCharges((emag, entMan.GetComponent<LimitedChargesComponent>(emag)));
            Assert.That(emagSys.TryEmagEffect(emag, cultist, aiCore), Is.False);
            Assert.That(chargesSys.GetCurrentCharges((emag, entMan.GetComponent<LimitedChargesComponent>(emag))), Is.EqualTo(chargesBefore));

            Assert.That(entMan.HasComponent<ClockworkCultistComponent>(stationBorg), Is.True);
            Assert.That(entMan.HasComponent<BlockLawChangeComponent>(stationBorg), Is.True);
            Assert.That(entMan.HasComponent<ClockworkCultistComponent>(deadBorg), Is.False);
            Assert.That(entMan.HasComponent<BlockLawChangeComponent>(scarab), Is.False);
            Assert.That(entMan.HasComponent<ClockworkCultistComponent>(syndieBorg), Is.False);
            Assert.That(entMan.HasComponent<ClockworkCultistComponent>(derelictBorg), Is.False);
            Assert.That(entMan.HasComponent<ClockworkCultistComponent>(xenoBorg), Is.False);

            var newAiCore = entMan.SpawnEntity("PlayerStationAiEmpty", coords.Offset(new Vector2(0f, -1f)));
            var oldSlot = containerSys.GetContainer(aiCore, StationAiCoreComponent.Container);
            var newSlot = containerSys.GetContainer(newAiCore, StationAiCoreComponent.Container);
            containerSys.Remove(aiBrain, oldSlot, force: true);
            Assert.That(entMan.HasComponent<ClockworkConvertedAiCoreComponent>(aiCore), Is.False);
            containerSys.Insert(aiBrain, newSlot);
            Assert.That(entMan.HasComponent<ClockworkConvertedAiCoreComponent>(newAiCore), Is.True);
            containerSys.Remove(aiBrain, newSlot, force: true);
            containerSys.Insert(aiBrain, oldSlot);

            var repeatAura = entMan.SpawnEntity("SunriseTouchSpellMidas", coords);
            Assert.That(handsSys.TryPickupAnyHand(cultist, repeatAura), Is.True);
            Assert.That(enchantSys.TryApplyMidasTouch(repeatAura, aiCore, cultist), Is.False);
            Assert.That(entMan.IsQueuedForDeletion(repeatAura), Is.False);

            mobStateSys.ChangeMobState(aiBrain, MobState.Dead);
            Assert.That(enchantSys.TryApplyMidasTouch(repeatAura, aiCore, cultist), Is.True);
            Assert.That(entMan.IsQueuedForDeletion(repeatAura), Is.True);
            Assert.That(entMan.IsQueuedForDeletion(aiCore), Is.True);

            var foundShell = false;
            foreach (var ent in lookupSys.GetEntitiesInRange(coords, 2.5f))
            {
                if (entMan.HasComponent<MarauderShellComponent>(ent))
                {
                    foundShell = true;
                    break;
                }
            }
            Assert.That(foundShell, Is.True);

            cancelledBorg = entMan.SpawnEntity("BorgChassisGeneric", coords.Offset(new Vector2(1f, -1f)));
            cancelledAura = entMan.SpawnEntity("SunriseTouchSpellMidas", coords);
            Assert.That(handsSys.TryPickupAnyHand(cultist, cancelledAura), Is.True);
            interactSys.InteractUsing(cultist, cancelledAura, cancelledBorg, entMan.GetComponent<TransformComponent>(cancelledBorg).Coordinates);
        });

        await pair.RunSeconds(2.0f);

        await server.WaitAssertion(() =>
        {
            Assert.That(cultistSys.TryDeconvertCultist(cultist), Is.True);
        });

        await pair.RunSeconds(7.5f);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<ClockworkCultistComponent>(cancelledBorg), Is.False);
        });

        await pair.CleanReturnAsync();
    }
}
