using Content.Shared.Stealth.Components;
using Content.Shared.Stealth;
using Content.Shared._Sunrise.ClockworkCult.ItemEnchant;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Client._Sunrise.ClockworkCult;
using Content.Client._Sunrise.RadialSelector;
using Content.Server._Sunrise.ClockworkCult;
using Content.Shared._Sunrise.ClockworkCult.Arsenal;
using Content.Shared._Sunrise.ClockworkCult.Arsenal.Components;
using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared._Sunrise.ItemEnchant;
using Content.Shared._Sunrise.RadialSelector;
using Content.Shared.Actions;
using Content.Shared.Armor;
using Content.Shared.Atmos.Components;
using Content.Shared.Bible.Components;
using Content.Shared.Body.Components;
using Content.Shared.Clothing.Components;
using Content.Shared.Clothing.EntitySystems;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.Eye.Blinding.Components;
using Content.Shared.Flash.Components;
using Content.Shared.Hands.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction.Components;
using Content.Shared.Interaction.Events;
using Content.Shared.Inventory;
using Content.Shared.Movement.Components;
using Content.Shared.Overlays;
using Content.Shared.Projectiles;
using Content.Shared.StatusEffectNew;
using Content.Shared.Stunnable;
using Content.Shared.Throwing;
using Content.Shared.Weapons.Melee;
using Content.Shared.Weapons.Melee.Events;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Events;
using Content.Shared.Weapons.Reflect;
using Content.Shared.Wieldable;
using Content.Shared.Wieldable.Components;
using Robust.Client.GameObjects;
using Robust.Shared.Audio;
using Robust.Shared.ContentPack;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;
using ServerUserInterfaceSystem = Robust.Server.GameObjects.UserInterfaceSystem;

namespace Content.IntegrationTests.Tests._Sunrise.ClockworkCult;

[TestFixture]
public sealed class ClockworkArsenalTest
{
    [Test]
    public async Task JudicialVisorUsesItemToggleInHandAndWhenEquipped()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var coords = (await pair.CreateTestMap()).GridCoords;
        await server.WaitAssertion(() =>
        {
            var user = em.SpawnEntity("MobHuman", coords);
            em.EnsureComponent<ClockworkCultistComponent>(user);
            var outsider = em.SpawnEntity("MobHuman", coords);
            var visor = em.SpawnEntity("SunriseJudicialVisor", coords);
            Assert.That(em.TryGetComponent<Content.Shared.Item.ItemToggle.Components.ItemToggleComponent>(visor, out var state), Is.True);
            var toggle = server.System<Content.Shared.Item.ItemToggle.ItemToggleSystem>();
            Assert.That(state!.Activated, Is.False);
            Assert.That(em.HasComponent<FlashImmunityComponent>(visor), Is.True);
            Assert.That(toggle.Toggle(visor, outsider), Is.False);
            Assert.That(server.System<SharedHandsSystem>().TryPickupAnyHand(user, visor), Is.True);
            var inHand = new UseInHandEvent(user);
            em.EventBus.RaiseLocalEvent(visor, inHand);
            Assert.That(state.Activated, Is.True);
            Assert.That(em.GetComponent<NightVisionComponent>(visor).Enabled, Is.True);
            Assert.That(em.HasComponent<FlashImmunityComponent>(visor), Is.False);
            var off = new Content.Shared.Toggleable.ToggleActionEvent { Performer = user };
            em.EventBus.RaiseLocalEvent(visor, off);
            Assert.That(off.Handled, Is.True);
            Assert.That(state.Activated, Is.False);
            Assert.That(em.HasComponent<FlashImmunityComponent>(visor), Is.True);
            var inventory = server.System<InventorySystem>();
            Assert.That(inventory.TryEquip(user, visor, "eyes", force: true), Is.True);
            var on = new Content.Shared.Toggleable.ToggleActionEvent { Performer = user };
            em.EventBus.RaiseLocalEvent(visor, on);
            Assert.That(on.Handled, Is.True);
            Assert.That(state.Activated, Is.True);
            Assert.That(em.GetComponent<ClothingComponent>(visor).EquippedPrefix, Is.EqualTo("on"));
            Assert.That(inventory.TryUnequip(user, "eyes", force: true), Is.True);
            Assert.That(state.Activated, Is.True);
            Assert.That(toggle.Toggle(visor, user), Is.True);
            Assert.That(em.GetComponent<NightVisionComponent>(visor).Enabled, Is.False);
            Assert.That(em.HasComponent<FlashImmunityComponent>(visor), Is.True);
        });
        await pair.CleanReturnAsync();
    }

    private static readonly EntProtoId SpearProtoId = "SunriseRatvarianSpear";
    private static readonly EntProtoId HammerProtoId = "SunriseClockHammer";
    private static readonly EntProtoId SwordProtoId = "SunriseClockSword";
    private static readonly EntProtoId BucklerProtoId = "SunriseBrassBuckler";
    private static readonly EntProtoId RobeProtoId = "SunriseClockworkRobe";
    private static readonly EntProtoId CuirassProtoId = "SunriseClockworkCuirass";
    private static readonly EntProtoId GauntletsProtoId = "SunriseClockworkGauntlets";
    private static readonly EntProtoId HelmetProtoId = "SunriseClockworkHelmet";
    private static readonly EntProtoId TreadsProtoId = "SunriseClockworkTreads";
    private static readonly EntProtoId HoodProtoId = "SunriseClockworkHood";
    private static readonly EntProtoId VisorProtoId = "SunriseJudicialVisor";
    private static readonly ProtoId<ItemEnchantPrototype> ReflectEnchantId = "ClockworkEnchantArmorReflect";

    private static readonly EntProtoId[] EnchantableArsenalIds =
    [
        SpearProtoId,
        HammerProtoId,
        SwordProtoId,
        BucklerProtoId,
        RobeProtoId,
        CuirassProtoId,
        GauntletsProtoId,
    ];

    private static readonly EntProtoId[] NonEnchantableArsenalIds =
    [
        HelmetProtoId,
        TreadsProtoId,
        HoodProtoId,
        VisorProtoId,
    ];

    [Test]
    public async Task ArsenalPrototypesUiKeysAndEnchantsValidTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var server = pair.Server;
        var client = pair.Client;
        var entMan = server.EntMan;
        var protoMan = server.ProtoMan;
        var resMan = server.ResolveDependency<IResourceManager>();
        var uiSys = server.System<ServerUserInterfaceSystem>();
        var cultistSys = server.System<ClockworkCultistSystem>();
        var handsSys = server.System<SharedHandsSystem>();

        var map = await pair.CreateTestMap();
        var coords = map.GridCoords;

        EntityUid player = default;
        EntityUid sword = default;
        EntityUid buckler = default;
        EntityUid gauntlets = default;

        await server.WaitAssertion(() =>
        {
            player = entMan.SpawnEntity("MobHuman", coords);
            server.PlayerMan.SetAttachedEntity(pair.Player!, player);
            Assert.That(cultistSys.TryConvertCultist(player, giveConversionItem: false), Is.True);

            // Проверка всех зачаровываемых предметов Арсенала: RadialSelectorUiKey, AllowedEnchants и powerCost: 0.
            foreach (var protoId in EnchantableArsenalIds)
            {
                var item = entMan.SpawnEntity(protoId, coords);
                Assert.That(uiSys.HasUi(item, RadialSelectorUiKey.Key), Is.True, $"Missing RadialSelectorUiKey.Key on {protoId}");
                Assert.That(entMan.TryGetComponent<EnchantableItemComponent>(item, out var enchantable), Is.True, $"Missing EnchantableItem on {protoId}");
                Assert.That(enchantable!.AllowedEnchants, Is.Not.Null.And.Not.Empty, $"Empty AllowedEnchants on {protoId}");

                foreach (var enchantId in enchantable.AllowedEnchants!)
                {
                    Assert.That(protoMan.TryIndex(enchantId, out var enchantProto), Is.True, $"Missing ItemEnchantPrototype {enchantId}");
                    Assert.That(enchantProto!.PowerCost, Is.EqualTo(0), $"Expected powerCost 0 on {enchantId}");
                    Assert.That(enchantProto.ApplySound, Is.Not.Null, $"Missing ApplySound on {enchantId}");
                    AssertSoundExists(enchantProto.ApplySound!, protoMan, resMan);
                }

                entMan.DeleteEntity(item);
            }

            // Незачаровываемая экипировка не должна иметь EnchantableItem.
            foreach (var protoId in NonEnchantableArsenalIds)
            {
                var item = entMan.SpawnEntity(protoId, coords);
                Assert.That(entMan.HasComponent<EnchantableItemComponent>(item), Is.False, $"Unexpected EnchantableItem on {protoId}");
                entMan.DeleteEntity(item);
            }

            // Отражение на Кирасе должно иметь ровно 7 зарядов по clockwork_items.dm.
            Assert.That(protoMan.TryIndex(ReflectEnchantId, out var reflectProto), Is.True);
            Assert.That(reflectProto!.Charges, Is.EqualTo(7));

            // На перчатках не должно быть собственного MeleeWeaponComponent.
            gauntlets = entMan.SpawnEntity(GauntletsProtoId, coords);
            Assert.That(entMan.HasComponent<MeleeWeaponComponent>(gauntlets), Is.False);

            // Одноручные Меч и Баклер открывают радиальное меню по Z при отсутствии активируемой чары.
            sword = entMan.SpawnEntity(SwordProtoId, coords);
            buckler = entMan.SpawnEntity(BucklerProtoId, coords);
            Assert.That(handsSys.TryPickupAnyHand(player, sword), Is.True);

            var useSword = new UseInHandEvent(player);
            entMan.EventBus.RaiseLocalEvent(sword, useSword);
            Assert.That(useSword.Handled, Is.True);
        });

        await pair.RunTicksSync(5);

        await client.WaitAssertion(() =>
        {
            var cSword = client.EntMan.GetEntity(entMan.GetNetEntity(sword));
            Assert.That(client.EntMan.TryGetComponent<UserInterfaceComponent>(cSword, out var cUi), Is.True);
            Assert.That(cUi!.ClientOpenInterfaces.TryGetValue(RadialSelectorUiKey.Key, out var bui), Is.True);
            Assert.That(bui, Is.InstanceOf<RadialSelectorBoundUserInterface>());
        });

        await server.WaitAssertion(() =>
        {
            handsSys.TryDrop(player, sword);
            Assert.That(handsSys.TryPickupAnyHand(player, buckler), Is.True);

            var useBuckler = new UseInHandEvent(player);
            entMan.EventBus.RaiseLocalEvent(buckler, useBuckler);
            Assert.That(useBuckler.Handled, Is.True);
        });

        await pair.RunTicksSync(5);

        await client.WaitAssertion(() =>
        {
            var cBuckler = client.EntMan.GetEntity(entMan.GetNetEntity(buckler));
            Assert.That(client.EntMan.TryGetComponent<UserInterfaceComponent>(cBuckler, out var cUi), Is.True);
            Assert.That(cUi!.ClientOpenInterfaces.TryGetValue(RadialSelectorUiKey.Key, out var bui), Is.True);
            Assert.That(bui, Is.InstanceOf<RadialSelectorBoundUserInterface>());
        });

        await pair.CleanReturnAsync();
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task ArsenalWeaponsAndEnchantsTest(bool alternateSettings)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var cultistSys = server.System<ClockworkCultistSystem>();
        var enchantSys = server.System<ClockworkItemEnchantSystem>();
        var arsenalSys = server.System<ClockworkArsenalSystem>();
        var handsSys = server.System<SharedHandsSystem>();
        var wieldSys = server.System<SharedWieldableSystem>();
        var statusSys = server.System<StatusEffectsSystem>();
        var damageSys = server.System<DamageableSystem>();
        var thrownSys = server.System<ThrownItemSystem>();
        var actionsSys = server.System<SharedActionsSystem>();

        var map = await pair.CreateTestMap();
        var coords = map.GridCoords;
        EntityUid spear = default;

        await server.WaitAssertion(() =>
        {
            var cultist = entMan.SpawnEntity("MobHuman", coords);
            var allyCultist = entMan.SpawnEntity("MobHuman", coords);
            var victim = entMan.SpawnEntity("MobHuman", coords);
            var chaplain = entMan.SpawnEntity("MobHuman", coords);
            var borg = entMan.SpawnEntity("BorgChassisSelectable", coords);

            Assert.That(cultistSys.TryConvertCultist(cultist, giveConversionItem: false), Is.True);
            Assert.That(cultistSys.TryConvertCultist(allyCultist, giveConversionItem: false), Is.True);
            entMan.EnsureComponent<BibleUserComponent>(chaplain);

            // 1. Ратварианское копьё: Confusion (StatusEffectSeeingRainbow через StatusEffectNew) и блок у BibleUser.
            spear = entMan.SpawnEntity(SpearProtoId, coords);
            Assert.That(handsSys.TryPickupAnyHand(cultist, spear), Is.True);
            Assert.That(wieldSys.TryWield(spear, cultist), Is.True);
            Assert.That(enchantSys.TryApplyEnchant(spear, "ClockworkEnchantSpearConfuse", cultist), Is.True);

            var confuseHit = new MeleeHitEvent(new List<EntityUid> { chaplain }, cultist, spear, new(), null);
            entMan.EventBus.RaiseLocalEvent(spear, confuseHit);
            Assert.That(statusSys.TryGetStatusEffect(chaplain, "StatusEffectSeeingRainbow", out _), Is.False);
            Assert.That(entMan.HasComponent<ActiveItemEnchantComponent>(spear), Is.False);

            Assert.That(enchantSys.TryApplyEnchant(spear, "ClockworkEnchantSpearConfuse", cultist), Is.True);
            var rainbowDuration = TimeSpan.FromSeconds(alternateSettings ? 7 : 30);
            entMan.GetComponent<ClockworkSpearConfuseEnchantComponent>(spear).RainbowDuration = rainbowDuration;
            var confuseVictimHit = new MeleeHitEvent(new List<EntityUid> { victim }, cultist, spear, new(), null);
            entMan.EventBus.RaiseLocalEvent(spear, confuseVictimHit);
            Assert.That(statusSys.TryGetStatusEffect(victim, "StatusEffectSeeingRainbow", out var rainbow), Is.True);
            Assert.That(entMan.GetComponent<Content.Shared.StatusEffectNew.Components.StatusEffectComponent>(rainbow!.Value).EndEffectTime - server.ResolveDependency<IGameTiming>().CurTime, Is.EqualTo(rainbowDuration));

            // Перехват брошенного копья союзным культистом без урона и втыкания.
            Assert.That(wieldSys.TryUnwield(spear, cultist), Is.True);
            handsSys.TryDrop(cultist, spear);
            var allyDmgBefore = damageSys.GetTotalDamage(allyCultist);
            var thrownComp = entMan.EnsureComponent<ThrownItemComponent>(spear);
            thrownComp.Thrower = cultist;
            thrownSys.ThrowCollideInteraction(thrownComp, spear, allyCultist);

            Assert.That(damageSys.GetTotalDamage(allyCultist), Is.EqualTo(allyDmgBefore));
            Assert.That(entMan.GetComponent<EmbeddableProjectileComponent>(spear).EmbeddedIntoUid, Is.Null);
            Assert.That(handsSys.IsHolding(allyCultist, spear, out _), Is.True);
            // Перехват подавляет только урон данного броска: соседние удары и лечение в том же тике работают.
            damageSys.TryChangeDamage(allyCultist, new DamageSpecifier { DamageDict = { ["Blunt"] = 10 } }, ignoreResistances: true, origin: cultist, ignoreVariance: true);
            Assert.That(damageSys.GetTotalDamage(allyCultist), Is.EqualTo(allyDmgBefore + 10));
            damageSys.TryChangeDamage(allyCultist, new DamageSpecifier { DamageDict = { ["Blunt"] = 5 } }, ignoreResistances: true, ignoreVariance: true);
            Assert.That(damageSys.GetTotalDamage(allyCultist), Is.EqualTo(allyDmgBefore + 15));
            damageSys.TryChangeDamage(allyCultist, new DamageSpecifier { DamageDict = { ["Blunt"] = -3 } }, ignoreResistances: true, origin: cultist, ignoreVariance: true);
            Assert.That(damageSys.GetTotalDamage(allyCultist), Is.EqualTo(allyDmgBefore + 12));
            var ordinary = entMan.SpawnEntity("Crowbar", coords);
            var ordinaryThrow = entMan.EnsureComponent<ThrownItemComponent>(ordinary);
            ordinaryThrow.Thrower = cultist;
            entMan.EnsureComponent<Content.Shared._Sunrise.Throwing.Components.SunriseThrownItemDamageComponent>(ordinary);
            thrownSys.ThrowCollideInteraction(ordinaryThrow, ordinary, allyCultist);
            Assert.That(damageSys.GetTotalDamage(allyCultist), Is.GreaterThan(allyDmgBefore + 12));

            handsSys.TryDrop(allyCultist, spear);

            // 2. Заводной молот: Crusher (бонус 15 Blunt + нокдаун) и блок об BibleUser.
            var hammer = entMan.SpawnEntity(HammerProtoId, coords);
            Assert.That(handsSys.TryPickupAnyHand(cultist, hammer), Is.True);
            Assert.That(wieldSys.TryWield(hammer, cultist), Is.True);
            Assert.That(enchantSys.TryApplyEnchant(hammer, "ClockworkEnchantHammerCrush", cultist), Is.True);

            var crushDamage = alternateSettings ? 31f : 15f;
            entMan.GetComponent<ClockworkHammerCrushEnchantComponent>(hammer).BonusDamage = new DamageSpecifier { DamageDict = { ["Blunt"] = crushDamage } };
            var victimDmgBeforeCrush = damageSys.GetPositiveDamage((victim, entMan.GetComponent<DamageableComponent>(victim))).GetTotal();
            var crushHit = new MeleeHitEvent(new List<EntityUid> { victim }, cultist, hammer, new(), null);
            entMan.EventBus.RaiseLocalEvent(hammer, crushHit);
            Assert.That((damageSys.GetPositiveDamage((victim, entMan.GetComponent<DamageableComponent>(victim))).GetTotal() - victimDmgBeforeCrush).Float(), Is.EqualTo(crushDamage).Within(crushDamage * MathF.Max(damageSys.PositiveVariance, damageSys.NegativeVariance) + 0.01f));
            Assert.That(entMan.HasComponent<KnockedDownComponent>(victim), Is.True);
            Assert.That(entMan.HasComponent<ActiveItemEnchantComponent>(hammer), Is.False);
            handsSys.TryDrop(cultist, hammer);

            // 3. Нержавеющий меч: Swordsman (снижение урона до 15 Slash, ускорение, Unremoveable, выдача/снятие действия чары), Bloodshed.
            var sword = entMan.SpawnEntity(SwordProtoId, coords);
            Assert.That(handsSys.TryPickupAnyHand(cultist, sword), Is.True);
            Assert.That(enchantSys.TryApplyEnchant(sword, "ClockworkEnchantSwordSwordsman", cultist), Is.True);

            // Зачарование меча прямо в руках сразу выдаёт действие с уникальным прототипом на панель культиста.
            Assert.That(entMan.TryGetComponent<ClockworkEnchantActivatableComponent>(sword, out var swordAct), Is.True);
            Assert.That(swordAct!.ActionEntity, Is.Not.Null);
            var swordActionId = swordAct.ActionEntity!.Value;
            Assert.That(actionsSys.GetActions(cultist).Any(a => a.Owner == swordActionId), Is.True);
            Assert.That(entMan.GetComponent<MetaDataComponent>(swordActionId).EntityPrototype?.ID, Is.EqualTo("ActionClockworkEnchantSwordSwordsman"));

            var swordsmanSettings = entMan.GetComponent<ClockworkSwordSwordsmanEnchantComponent>(sword);
            swordsmanSettings.AttackRateMultiplier = alternateSettings ? 3f : 2f;
            swordsmanSettings.Damage = alternateSettings ? 11f : 15f;
            swordsmanSettings.Duration = TimeSpan.FromSeconds(alternateSettings ? 4 : 9);
            var swordUse = new UseInHandEvent(cultist);
            entMan.EventBus.RaiseLocalEvent(sword, swordUse);
            Assert.That(swordUse.Handled, Is.True);
            Assert.That(entMan.TryGetComponent<ClockworkSwordsmanBuffComponent>(sword, out var swordsmanBuff), Is.True);
            Assert.That(entMan.HasComponent<UnremoveableComponent>(sword), Is.True);
            Assert.That(entMan.GetComponent<MeleeWeaponComponent>(sword).AttackRate, Is.EqualTo(1.25f * swordsmanSettings.AttackRateMultiplier).Within(0.01f));

            var getDmg = new GetMeleeDamageEvent(sword, new DamageSpecifier { DamageDict = { ["Slash"] = 25 } }, new(), cultist);
            entMan.EventBus.RaiseLocalEvent(sword, ref getDmg);
            Assert.That(getDmg.Damage.DamageDict["Slash"].Float(), Is.EqualTo(swordsmanSettings.Damage));
            Assert.That(swordsmanBuff!.EndTime - server.ResolveDependency<IGameTiming>().CurTime, Is.EqualTo(swordsmanSettings.Duration));

            arsenalSys.EndSwordsmanBuff((sword, swordsmanBuff!), deductCharge: true, notify: false);
            Assert.That(entMan.HasComponent<ClockworkSwordsmanBuffComponent>(sword), Is.False);
            Assert.That(entMan.HasComponent<UnremoveableComponent>(sword), Is.False);
            Assert.That(entMan.GetComponent<MeleeWeaponComponent>(sword).AttackRate, Is.EqualTo(1.25f).Within(0.01f));
            Assert.That(entMan.HasComponent<ActiveItemEnchantComponent>(sword), Is.False);
            Assert.That(actionsSys.GetActions(cultist).Any(a => a.Owner == swordActionId), Is.False);

            // Bloodshed: потеря крови и кровотечение.
            // Чужой запрет снятия не принадлежит усилению мечника и переживает его завершение.
            entMan.EnsureComponent<UnremoveableComponent>(sword);
            Assert.That(enchantSys.TryApplyEnchant(sword, "ClockworkEnchantSwordSwordsman", cultist), Is.True);
            Assert.That(arsenalSys.TryActivateSwordsman((sword, entMan.GetComponent<ClockworkSwordSwordsmanEnchantComponent>(sword)), cultist), Is.True);
            arsenalSys.EndSwordsmanBuff((sword, entMan.GetComponent<ClockworkSwordsmanBuffComponent>(sword)), deductCharge: true, notify: false);
            Assert.That(entMan.HasComponent<UnremoveableComponent>(sword), Is.True);
            entMan.RemoveComponent<UnremoveableComponent>(sword);

            Assert.That(enchantSys.TryApplyEnchant(sword, "ClockworkEnchantSwordBloodshed", cultist), Is.True);
            var bloodshedHit = new MeleeHitEvent(new List<EntityUid> { victim }, cultist, sword, new(), null);
            entMan.EventBus.RaiseLocalEvent(sword, bloodshedHit);
            Assert.That(entMan.GetComponent<BloodstreamComponent>(victim).BleedAmount, Is.GreaterThan(0f));
            handsSys.TryDrop(cultist, sword);

            // 4. Латунный баклер: Flash не слепит культистов и боргов, но даёт эффект людям в LOS.
            var humanBystander = entMan.SpawnEntity("MobHuman", coords);
            var buckler = entMan.SpawnEntity(BucklerProtoId, coords);
            Assert.That(handsSys.TryPickupAnyHand(cultist, buckler), Is.True);
            Assert.That(enchantSys.TryApplyEnchant(buckler, "ClockworkEnchantBucklerFlash", cultist), Is.True);

            var lightDuration = TimeSpan.FromSeconds(alternateSettings ? 0.7 : 0.2);
            entMan.GetComponent<ClockworkBucklerFlashEnchantComponent>(buckler).LightDuration = lightDuration;
            var flashUse = new UseInHandEvent(cultist);
            entMan.EventBus.RaiseLocalEvent(buckler, flashUse);
            Assert.That(flashUse.Handled, Is.True);
            Assert.That(entMan.GetComponent<ClockworkBucklerComponent>(buckler).LightOffTime - server.ResolveDependency<IGameTiming>().CurTime, Is.EqualTo(lightDuration));
            Assert.That(statusSys.TryGetStatusEffect(humanBystander, "StatusEffectSeeingRainbow", out _), Is.True);
            Assert.That(statusSys.TryGetStatusEffect(allyCultist, "StatusEffectSeeingRainbow", out _), Is.False);
            Assert.That(statusSys.TryGetStatusEffect(borg, "StatusEffectSeeingRainbow", out _), Is.False);
            Assert.That(entMan.HasComponent<ActiveItemEnchantComponent>(buckler), Is.False);
        });

        await pair.RunTicksSync(2);

        // После тика перехвата союзным культистом EmbedOnThrow должен автоматически восстановиться в true.
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.GetComponent<EmbeddableProjectileComponent>(spear).EmbedOnThrow, Is.True);
        });

        // Проверяем, что SunriseRatvarianSpear после втыкания сохраняет ту же ориентацию, что и ванильное Spear.
        EntityUid vanillaSpear = default;
        EntityUid clockSpear = default;
        EntityUid embedTarget1 = default;
        EntityUid embedTarget2 = default;
        await server.WaitAssertion(() =>
        {
            var throwSys = server.System<ThrowingSystem>();
            var testOrigin1 = coords.Offset(new Vector2(0f, 6f));
            var testOrigin2 = coords.Offset(new Vector2(0f, 9f));
            var thrower = entMan.SpawnEntity("MobHuman", testOrigin1);
            Assert.That(cultistSys.TryConvertCultist(thrower, giveConversionItem: false), Is.True);
            embedTarget1 = entMan.SpawnEntity("MobHuman", testOrigin1.Offset(new Vector2(2f, 0f)));
            embedTarget2 = entMan.SpawnEntity("MobHuman", testOrigin2.Offset(new Vector2(2f, 0f)));
            vanillaSpear = entMan.SpawnEntity("Spear", testOrigin1.Offset(new Vector2(0.5f, 0f)));
            clockSpear = entMan.SpawnEntity(SpearProtoId, testOrigin2.Offset(new Vector2(0.5f, 0f)));
            throwSys.TryThrow(vanillaSpear, new Vector2(3f, 0f), 10f, thrower);
            throwSys.TryThrow(clockSpear, new Vector2(3f, 0f), 10f, thrower);
        });

        await pair.RunTicksSync(15);

        await server.WaitAssertion(() =>
        {
            var xformSys = server.System<SharedTransformSystem>();
            var vRot = xformSys.GetWorldRotation(vanillaSpear).Degrees;
            var cRot = xformSys.GetWorldRotation(clockSpear).Degrees;
            Assert.That(entMan.GetComponent<EmbeddableProjectileComponent>(vanillaSpear).EmbeddedIntoUid, Is.EqualTo(embedTarget1));
            Assert.That(entMan.GetComponent<EmbeddableProjectileComponent>(clockSpear).EmbeddedIntoUid, Is.EqualTo(embedTarget2));
            Assert.That(cRot, Is.EqualTo(vRot).Within(1.0));
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ArsenalArmorGlovesBuffCleanupAndVisorTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var server = pair.Server;
        var client = pair.Client;
        var entMan = server.EntMan;
        var timing = server.ResolveDependency<IGameTiming>();
        var cultistSys = server.System<ClockworkCultistSystem>();
        var enchantSys = server.System<ClockworkItemEnchantSystem>();
        var arsenalSys = server.System<ClockworkArsenalSystem>();
        var actionsSys = server.System<SharedActionsSystem>();
        var invSys = server.System<InventorySystem>();
        var damageSys = server.System<DamageableSystem>();
        var statusSys = server.System<StatusEffectsSystem>();

        var map = await pair.CreateTestMap();
        var coords = map.GridCoords;

        EntityUid cultist = default;
        EntityUid target = default;
        EntityUid robe = default;
        EntityUid visor = default;

        await server.WaitAssertion(() =>
        {
            cultist = entMan.SpawnEntity("MobHuman", coords);
            target = entMan.SpawnEntity("MobHuman", coords);
            server.PlayerMan.SetAttachedEntity(pair.Player!, cultist);

            Assert.That(cultistSys.TryConvertCultist(cultist, giveConversionItem: false), Is.True);
            var revealed = entMan.EnsureComponent<ClockworkRevealedComponent>(cultist);
            revealed.PowerRevealed = true;
            entMan.Dirty(cultist, revealed);

            // 1. Роба скрывает свечение раскрытых рук, ускоряет (8с), возвращает базовую скорость,
            // мгновенно выдаёт/снимает действие чары с уникальной иконкой и сбрасывает камуфляж при атаке оружием.
            robe = entMan.SpawnEntity(RobeProtoId, coords);
            Assert.That(invSys.TryEquip(cultist, robe, "outerClothing", force: true), Is.True);
            var baseSprintSpeed = entMan.GetComponent<MovementSpeedModifierComponent>(cultist).CurrentSprintSpeed;

            Assert.That(enchantSys.TryApplyEnchant(robe, "ClockworkEnchantRobeSpeed", cultist), Is.True);
            Assert.That(entMan.TryGetComponent<ClockworkEnchantActivatableComponent>(robe, out var robeSpeedAct), Is.True);
            Assert.That(robeSpeedAct!.ActionEntity, Is.Not.Null);
            var robeSpeedActionId = robeSpeedAct.ActionEntity!.Value;
            Assert.That(actionsSys.GetActions(cultist).Any(a => a.Owner == robeSpeedActionId), Is.True);
            Assert.That(entMan.GetComponent<MetaDataComponent>(robeSpeedActionId).EntityPrototype?.ID, Is.EqualTo("ActionClockworkEnchantRobeSpeed"));

            var activateEv = new ClockworkActivateEnchantActionEvent { Performer = cultist };
            entMan.EventBus.RaiseLocalEvent(robe, activateEv);
            Assert.That(activateEv.Handled, Is.True);
            Assert.That(entMan.TryGetComponent<ClockworkRobeSpeedBuffComponent>(robe, out var speedBuff), Is.True);
            var duration = speedBuff!.EndTime - timing.CurTime;
            Assert.That(duration.TotalSeconds, Is.EqualTo(8.0).Within(0.5));
            Assert.That(entMan.GetComponent<MovementSpeedModifierComponent>(cultist).CurrentSprintSpeed, Is.GreaterThan(baseSprintSpeed));

            // Разэкипировка гарантированно откатывает бафф и возвращает скорость к базовой.
            entMan.RemoveComponent<UnremoveableComponent>(robe);
            Assert.That(invSys.TryUnequip(cultist, "outerClothing", force: true), Is.True);
            Assert.That(entMan.HasComponent<ClockworkRobeSpeedBuffComponent>(robe), Is.False);
            Assert.That(entMan.GetComponent<MovementSpeedModifierComponent>(cultist).CurrentSprintSpeed, Is.EqualTo(baseSprintSpeed).Within(0.01f));
            Assert.That(actionsSys.GetActions(cultist).Any(a => a.Owner == robeSpeedActionId), Is.False);
            Assert.That(invSys.TryEquip(cultist, robe, "outerClothing", force: true), Is.True);

            // Камуфляж робы прерывается при атаке оружием в руках, а дизенчант сразу убирает действие с панели.
            Assert.That(enchantSys.TryApplyEnchant(robe, "ClockworkEnchantRobeInvis", cultist), Is.True);
            Assert.That(entMan.TryGetComponent<ClockworkEnchantActivatableComponent>(robe, out var robeInvisAct), Is.True);
            Assert.That(robeInvisAct!.ActionEntity, Is.Not.Null);
            var robeInvisActionId = robeInvisAct.ActionEntity!.Value;
            Assert.That(actionsSys.GetActions(cultist).Any(a => a.Owner == robeInvisActionId), Is.True);
            Assert.That(entMan.GetComponent<MetaDataComponent>(robeInvisActionId).EntityPrototype?.ID, Is.EqualTo("ActionClockworkEnchantRobeInvis"));

            var existingStealth = entMan.EnsureComponent<StealthComponent>(cultist);
            var stealthSystem = server.System<SharedStealthSystem>();
            stealthSystem.SetEnabled(cultist, false, existingStealth);
            stealthSystem.SetVisibility(cultist, 0.25f, existingStealth);
            entMan.EnsureComponent<UnremoveableComponent>(robe);
            var invisActivateEv = new ClockworkActivateEnchantActionEvent { Performer = cultist };
            entMan.EventBus.RaiseLocalEvent(robe, invisActivateEv);
            Assert.That(invisActivateEv.Handled, Is.True);
            Assert.That(entMan.HasComponent<ClockworkRobeInvisBuffComponent>(robe), Is.True);

            var armedWeapon = entMan.SpawnEntity(SwordProtoId, coords);
            var armedAttack = new MeleeAttackEvent(armedWeapon);
            entMan.EventBus.RaiseLocalEvent(cultist, ref armedAttack);
            Assert.That(entMan.HasComponent<ClockworkRobeInvisBuffComponent>(robe), Is.False);
            Assert.That(actionsSys.GetActions(cultist).Any(a => a.Owner == robeInvisActionId), Is.False);
            Assert.That(entMan.HasComponent<UnremoveableComponent>(robe), Is.True);
            Assert.That(entMan.GetComponent<StealthComponent>(cultist).Enabled, Is.False);
            stealthSystem.SetEnabled(cultist, true, existingStealth);
            Assert.That(stealthSystem.GetVisibility(cultist, existingStealth), Is.EqualTo(0.25f).Within(0.001f));
            entMan.RemoveComponent<StealthComponent>(cultist);
            entMan.RemoveComponent<UnremoveableComponent>(robe);
            entMan.DeleteEntity(armedWeapon);

            // Камуфляж робы также прерывается реальным выстрелом (SelfBeforeGunShotEvent),
            // а капюшон SunriseClockworkHood переключается через ToggleableClothing.
            Assert.That(enchantSys.TryApplyEnchant(robe, "ClockworkEnchantRobeInvis", cultist), Is.True);
            var invisShootActivateEv = new ClockworkActivateEnchantActionEvent { Performer = cultist };
            entMan.EventBus.RaiseLocalEvent(robe, invisShootActivateEv);
            Assert.That(invisShootActivateEv.Handled, Is.True);
            Assert.That(entMan.HasComponent<ClockworkRobeInvisBuffComponent>(robe), Is.True);

            var dummyGun = entMan.SpawnEntity(null, coords);
            var gunComp = entMan.EnsureComponent<GunComponent>(dummyGun);
            var beforeShotEv = new SelfBeforeGunShotEvent(cultist, (dummyGun, gunComp), new());
            entMan.EventBus.RaiseLocalEvent(cultist, beforeShotEv);
            Assert.That(entMan.HasComponent<ClockworkRobeInvisBuffComponent>(robe), Is.False);
            entMan.DeleteEntity(dummyGun);

            var toggleHoodOn = new ToggleClothingEvent { Performer = cultist };
            entMan.EventBus.RaiseLocalEvent(robe, toggleHoodOn);
            Assert.That(invSys.TryGetSlotEntity(cultist, "head", out var equippedHood), Is.True);
            Assert.That(entMan.GetComponent<MetaDataComponent>(equippedHood!.Value).EntityPrototype?.ID, Is.EqualTo("SunriseClockworkHood"));

            var toggleHoodOff = new ToggleClothingEvent { Performer = cultist };
            entMan.EventBus.RaiseLocalEvent(robe, toggleHoodOff);
            Assert.That(invSys.TryGetSlotEntity(cultist, "head", out _), Is.False);
        });

        await pair.RunTicksSync(5);

        await client.WaitAssertion(() =>
        {
            var cCultist = client.EntMan.GetEntity(entMan.GetNetEntity(cultist));
            var cSprite = client.EntMan.GetComponent<SpriteComponent>(cCultist);
            var leftArmLayer = cSprite.AllLayers.FirstOrDefault(l => l.RsiState.Name == "clocked_l_arm");
            Assert.That(leftArmLayer, Is.Not.Null);
            Assert.That(leftArmLayer!.Visible, Is.False);
        });

        await server.WaitAssertion(() =>
        {
            Assert.That(invSys.TryUnequip(cultist, "outerClothing", force: true), Is.True);
        });

        await pair.RunTicksSync(5);

        await client.WaitAssertion(() =>
        {
            var cCultist = client.EntMan.GetEntity(entMan.GetNetEntity(cultist));
            var cSprite = client.EntMan.GetComponent<SpriteComponent>(cCultist);
            var leftArmLayer = cSprite.AllLayers.FirstOrDefault(l => l.RsiState.Name == "clocked_l_arm");
            Assert.That(leftArmLayer, Is.Not.Null);
            Assert.That(leftArmLayer!.Visible, Is.True);
        });

        await server.WaitAssertion(() =>
        {
            entMan.RemoveComponent<ClockworkRevealedComponent>(cultist);

            // 2. Кираса: Reflection на УЖЕ надетой кирасе и списание заряда при hitscan-отражении.
            var cuirass = entMan.SpawnEntity(CuirassProtoId, coords);
            Assert.That(invSys.TryEquip(cultist, cuirass, "outerClothing", force: true), Is.True);
            Assert.That(enchantSys.TryApplyEnchant(cuirass, "ClockworkEnchantArmorReflect", cultist), Is.True);
            Assert.That(entMan.GetComponent<ReflectComponent>(cuirass).InRightPlace, Is.True);

            var shooter = entMan.SpawnEntity("MobHuman", coords);
            var hitscanEv = new HitScanReflectAttemptEvent(shooter, cuirass, ReflectType.Energy, Vector2.UnitX, false);
            entMan.EventBus.RaiseLocalEvent(cultist, ref hitscanEv);
            Assert.That(hitscanEv.Reflected, Is.True);
            Assert.That(hitscanEv.Reflector, Is.EqualTo(cuirass));
            Assert.That(entMan.GetComponent<ActiveItemEnchantComponent>(cuirass).RemainingCharges, Is.EqualTo(6));

            // Если хитскан уже был отражён до кирасы (например, баклером), заряд кирасы не тратится.
            var alreadyReflectedEv = new HitScanReflectAttemptEvent(shooter, cuirass, ReflectType.Energy, Vector2.UnitX, true);
            entMan.EventBus.RaiseLocalEvent(cultist, ref alreadyReflectedEv);
            Assert.That(alreadyReflectedEv.Reflected, Is.True);
            Assert.That(entMan.GetComponent<ActiveItemEnchantComponent>(cuirass).RemainingCharges, Is.EqualTo(6));

            // Другая вещь действительно отражает луч, а не только оставляет флаг Reflected.
            var otherReflector = entMan.SpawnEntity(BucklerProtoId, coords);
            var otherReflect = entMan.EnsureComponent<ReflectComponent>(otherReflector);
            otherReflect.ReflectProb = 1f;
            otherReflect.Reflects = ReflectType.Energy;
            var reflectedElsewhere = new HitScanReflectAttemptEvent(shooter, cuirass, ReflectType.Energy, Vector2.UnitX, false);
            entMan.EventBus.RaiseLocalEvent(otherReflector, ref reflectedElsewhere);
            Assert.That(reflectedElsewhere.Reflector, Is.EqualTo(otherReflector));
            var relayed = new InventoryRelayedEvent<HitScanReflectAttemptEvent>(reflectedElsewhere, cultist);
            entMan.EventBus.RaiseLocalEvent(cuirass, relayed);
            Assert.That(entMan.GetComponent<ActiveItemEnchantComponent>(cuirass).RemainingCharges, Is.EqualTo(6));

            // При попадании непосредственно в предмет отражение также расходует его заряд.
            var direct = new HitScanReflectAttemptEvent(shooter, cuirass, ReflectType.Energy, Vector2.UnitX, false);
            entMan.EventBus.RaiseLocalEvent(cuirass, ref direct);
            Assert.That(direct.Reflector, Is.EqualTo(cuirass));
            Assert.That(entMan.GetComponent<ActiveItemEnchantComponent>(cuirass).RemainingCharges, Is.EqualTo(5));

            // 3. Кираса: Absorb не сгорает на лечении и внутреннем удушье, но поглощает внешний боевой удар.
            Assert.That(enchantSys.TryApplyEnchant(cuirass, "ClockworkEnchantArmorAbsorb", cultist), Is.True);
            damageSys.TryChangeDamage(cultist, new DamageSpecifier { DamageDict = { ["Asphyxiation"] = 5 } }, origin: null);
            Assert.That(entMan.HasComponent<ClockworkArmorAbsorbEnchantComponent>(cuirass), Is.True);

            damageSys.TryChangeDamage(cultist, new DamageSpecifier { DamageDict = { ["Blunt"] = -5 } }, origin: null);
            Assert.That(entMan.HasComponent<ClockworkArmorAbsorbEnchantComponent>(cuirass), Is.True);

            entMan.GetComponent<ClockworkArmorAbsorbEnchantComponent>(cuirass).CombatDamageTypes = ["Slash"];
            var hpBeforeInternal = damageSys.GetPositiveDamage((cultist, entMan.GetComponent<DamageableComponent>(cultist))).GetTotal();
            damageSys.TryChangeDamage(cultist, new DamageSpecifier { DamageDict = { ["Blunt"] = 5 } }, origin: null, ignoreVariance: true);
            Assert.That(damageSys.GetPositiveDamage((cultist, entMan.GetComponent<DamageableComponent>(cultist))).GetTotal(), Is.GreaterThan(hpBeforeInternal));
            Assert.That(entMan.HasComponent<ClockworkArmorAbsorbEnchantComponent>(cuirass), Is.True);
            var hpBeforeSlash = damageSys.GetPositiveDamage((cultist, entMan.GetComponent<DamageableComponent>(cultist))).GetTotal();
            damageSys.TryChangeDamage(cultist, new DamageSpecifier { DamageDict = { ["Slash"] = 5 } }, origin: null, ignoreVariance: true);
            Assert.That(damageSys.GetPositiveDamage((cultist, entMan.GetComponent<DamageableComponent>(cultist))).GetTotal(), Is.EqualTo(hpBeforeSlash));
            Assert.That(entMan.HasComponent<ClockworkArmorAbsorbEnchantComponent>(cuirass), Is.False);

            Assert.That(enchantSys.TryApplyEnchant(cuirass, "ClockworkEnchantArmorAbsorb", cultist), Is.True);
            entMan.GetComponent<ClockworkArmorAbsorbEnchantComponent>(cuirass).CombatDamageTypes = ["Slash"];
            var hpBeforeCombat = damageSys.GetPositiveDamage((cultist, entMan.GetComponent<DamageableComponent>(cultist))).GetTotal();
            damageSys.TryChangeDamage(cultist, new DamageSpecifier { DamageDict = { ["Blunt"] = 25 } }, origin: shooter);
            Assert.That(damageSys.GetPositiveDamage((cultist, entMan.GetComponent<DamageableComponent>(cultist))).GetTotal(), Is.EqualTo(hpBeforeCombat));
            Assert.That(entMan.HasComponent<ClockworkArmorAbsorbEnchantComponent>(cuirass), Is.False);
            entMan.DeleteEntity(shooter);

            // 4. Кираса: Harden временно подменяет DamageModifierSet без мутации прототипа и откатывает при снятии.
            var origModifiers = entMan.GetComponent<ArmorComponent>(cuirass).Modifiers;
            Assert.That(enchantSys.TryApplyEnchant(cuirass, "ClockworkEnchantArmorHarden", cultist), Is.True);
            var hardenActivate = new ClockworkActivateEnchantActionEvent { Performer = cultist };
            entMan.EventBus.RaiseLocalEvent(cuirass, hardenActivate);
            Assert.That(hardenActivate.Handled, Is.True);

            var hardenedModifiers = entMan.GetComponent<ArmorComponent>(cuirass).Modifiers;
            Assert.That(hardenedModifiers, Is.Not.SameAs(origModifiers));
            Assert.That(hardenedModifiers.Coefficients["Blunt"], Is.EqualTo(0.2f).Within(0.01f));
            Assert.That(hardenedModifiers.Coefficients["Piercing"], Is.EqualTo(0.3f).Within(0.01f));
            Assert.That(origModifiers.Coefficients["Blunt"], Is.EqualTo(0.55f).Within(0.01f));

            entMan.RemoveComponent<UnremoveableComponent>(cuirass);
            Assert.That(invSys.TryUnequip(cultist, "outerClothing", force: true), Is.True);
            Assert.That(entMan.GetComponent<ArmorComponent>(cuirass).Modifiers, Is.SameAs(origModifiers));

            // 5. Перчатки: хуки на носителе для Hands of North Star (включая снятие Unremoveable), Stunning и Red Flame.
            var gloves = entMan.SpawnEntity(GauntletsProtoId, coords);
            Assert.That(invSys.TryEquip(cultist, gloves, "gloves", force: true), Is.True);
            Assert.That(enchantSys.TryApplyEnchant(gloves, "ClockworkEnchantGlovesFastpunch", cultist), Is.True);

            var fastEv = new ClockworkActivateEnchantActionEvent { Performer = cultist };
            entMan.EventBus.RaiseLocalEvent(gloves, fastEv);
            Assert.That(fastEv.Handled, Is.True);
            Assert.That(entMan.HasComponent<UnremoveableComponent>(gloves), Is.True);
            Assert.That(entMan.TryGetComponent<ClockworkGlovesFastpunchBuffComponent>(gloves, out var fastBuff), Is.True);

            var unarmedRate = new GetMeleeAttackRateEvent(cultist, 1f, 1f, cultist);
            entMan.EventBus.RaiseLocalEvent(cultist, ref unarmedRate);
            Assert.That(unarmedRate.Multipliers, Is.EqualTo(3f).Within(0.01f));

            var armedDummy = entMan.SpawnEntity(SwordProtoId, coords);
            var armedRate = new GetMeleeAttackRateEvent(armedDummy, 1f, 1f, cultist);
            entMan.EventBus.RaiseLocalEvent(cultist, ref armedRate);
            Assert.That(armedRate.Multipliers, Is.EqualTo(1f).Within(0.01f));
            entMan.DeleteEntity(armedDummy);

            arsenalSys.EndGlovesFastpunchBuff((gloves, fastBuff!), deductCharge: true, notify: false);
            Assert.That(entMan.HasComponent<ClockworkGlovesFastpunchBuffComponent>(gloves), Is.False);
            Assert.That(entMan.HasComponent<UnremoveableComponent>(gloves), Is.False);

            Assert.That(enchantSys.TryApplyEnchant(gloves, "ClockworkEnchantGlovesStunhand", cultist), Is.True);
            var stunPunch = new MeleeHitEvent(new List<EntityUid> { target }, cultist, cultist, new(), null);
            entMan.EventBus.RaiseLocalEvent(cultist, stunPunch);
            Assert.That(statusSys.TryGetStatusEffect(target, SharedStunSystem.StunId, out _), Is.True);
            Assert.That(entMan.HasComponent<KnockedDownComponent>(target), Is.True);
        });

        await pair.RunTicksSync(2);

        await server.WaitAssertion(() =>
        {
            var gloves = invSys.TryGetSlotEntity(cultist, "gloves", out var eq) ? eq.Value : default;
            Assert.That(enchantSys.TryApplyEnchant(gloves, "ClockworkEnchantGlovesFire", cultist), Is.True);
            var fireActivate = new ClockworkActivateEnchantActionEvent { Performer = cultist };
            entMan.EventBus.RaiseLocalEvent(gloves, fireActivate);
            Assert.That(fireActivate.Handled, Is.True);

            var firePunch = new MeleeHitEvent(new List<EntityUid> { target }, cultist, cultist, new(), null);
            entMan.EventBus.RaiseLocalEvent(cultist, firePunch);
            Assert.That(entMan.GetComponent<FlammableComponent>(target).OnFire, Is.True);

            // 6. Визор вершителя: переключение режимов (защита от вспышек <-> ночное зрение) и визуал.
            visor = entMan.SpawnEntity(VisorProtoId, coords);
            Assert.That(invSys.TryEquip(cultist, visor, "eyes", force: true), Is.True);
            Assert.That(entMan.HasComponent<FlashImmunityComponent>(visor), Is.True);
            Assert.That(entMan.GetComponent<NightVisionComponent>(visor).Enabled, Is.False);

            var visorOn = new Content.Shared.Toggleable.ToggleActionEvent { Performer = cultist };
            entMan.EventBus.RaiseLocalEvent(visor, visorOn);
            Assert.That(visorOn.Handled, Is.True);
            Assert.That(entMan.HasComponent<FlashImmunityComponent>(visor), Is.False);
            Assert.That(entMan.GetComponent<NightVisionComponent>(visor).Enabled, Is.True);
            Assert.That(entMan.GetComponent<ClothingComponent>(visor).EquippedPrefix, Is.EqualTo("on"));
        });

        await pair.RunTicksSync(5);

        await client.WaitAssertion(() =>
        {
            var cVisor = client.EntMan.GetEntity(entMan.GetNetEntity(visor));
            var cSprite = client.EntMan.GetComponent<SpriteComponent>(cVisor);
            var layer = cSprite.AllLayers.First();
            Assert.That(layer.RsiState.Name, Is.EqualTo("judicial_visor_1"));
        });

        await server.WaitAssertion(() =>
        {
            var visorOff = new Content.Shared.Toggleable.ToggleActionEvent { Performer = cultist };
            entMan.EventBus.RaiseLocalEvent(visor, visorOff);
            Assert.That(visorOff.Handled, Is.True);
            Assert.That(entMan.HasComponent<FlashImmunityComponent>(visor), Is.True);
            Assert.That(entMan.GetComponent<NightVisionComponent>(visor).Enabled, Is.False);
            Assert.That(entMan.GetComponent<ClothingComponent>(visor).EquippedPrefix, Is.Null);
        });

        await pair.RunTicksSync(5);

        await client.WaitAssertion(() =>
        {
            var cVisor = client.EntMan.GetEntity(entMan.GetNetEntity(visor));
            var cSprite = client.EntMan.GetComponent<SpriteComponent>(cVisor);
            var layer = cSprite.AllLayers.First();
            Assert.That(layer.RsiState.Name, Is.EqualTo("judicial_visor_0"));
        });

        await pair.CleanReturnAsync();
    }

    [TestCase("RobeSpeed", false)]
    [TestCase("RobeSpeed", true)]
    [TestCase("RobeInvis", false)]
    [TestCase("RobeInvis", true)]
    [TestCase("ArmorHarden", false)]
    [TestCase("ArmorHarden", true)]
    [TestCase("GlovesFastpunch", false)]
    [TestCase("GlovesFastpunch", true)]
    [TestCase("GlovesFire", false)]
    [TestCase("GlovesFire", true)]
    public async Task AlternateWearableSettingsExpireAndDisenchant(string effect, bool disenchant)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var inventory = server.System<InventorySystem>();
        var enchant = server.System<ClockworkItemEnchantSystem>();
        var stealthSystem = server.System<SharedStealthSystem>();
        var timing = server.ResolveDependency<IGameTiming>();
        var map = await pair.CreateTestMap();
        var duration = TimeSpan.FromSeconds(1);
        EntityUid wearer = default;
        EntityUid item = default;
        StealthComponent originalStealth = default!;
        DamageModifierSet originalArmor = null;
        float originalSpeed = 0;

        bool HasBuff()
        {
            return effect switch
            {
                "RobeSpeed" => entMan.HasComponent<ClockworkRobeSpeedBuffComponent>(item),
                "RobeInvis" => entMan.HasComponent<ClockworkRobeInvisBuffComponent>(item),
                "ArmorHarden" => entMan.HasComponent<ClockworkCuirassHardenBuffComponent>(item),
                "GlovesFastpunch" => entMan.HasComponent<ClockworkGlovesFastpunchBuffComponent>(item),
                "GlovesFire" => entMan.HasComponent<ClockworkGlovesFireBuffComponent>(item),
                _ => throw new ArgumentOutOfRangeException(nameof(effect)),
            };
        }

        await server.WaitPost(() =>
        {
            wearer = entMan.SpawnEntity("MobHuman", map.GridCoords);
            entMan.RemoveComponent<Content.Server._Sunrise.Mood.MoodComponent>(wearer);
            server.System<Content.Shared.Movement.Systems.MovementSpeedModifierSystem>().RefreshMovementSpeedModifiers(wearer);
            Assert.That(server.System<ClockworkCultistSystem>().TryConvertCultist(wearer, giveConversionItem: false), Is.True);
            var prototype = effect.StartsWith("Robe") ? RobeProtoId : effect == "ArmorHarden" ? CuirassProtoId : GauntletsProtoId;
            item = entMan.SpawnEntity(prototype, map.GridCoords);
            var slot = effect.StartsWith("Gloves") ? "gloves" : "outerClothing";
            Assert.That(inventory.TryEquip(wearer, item, slot, force: true), Is.True);
            originalSpeed = entMan.GetComponent<MovementSpeedModifierComponent>(wearer).CurrentSprintSpeed;
            originalStealth = entMan.EnsureComponent<StealthComponent>(wearer);
            stealthSystem.SetEnabled(wearer, false, originalStealth);
            stealthSystem.SetVisibility(wearer, 0.25f, originalStealth);
            entMan.EnsureComponent<UnremoveableComponent>(item);
            Assert.That(enchant.TryApplyEnchant(item, "ClockworkEnchant" + effect, wearer), Is.True);

            switch (effect)
            {
                case "RobeSpeed":
                    var speed = entMan.GetComponent<ClockworkRobeSpeedEnchantComponent>(item);
                    speed.Duration = duration;
                    speed.SpeedModifier = 1.8f;
                    break;
                case "RobeInvis":
                    entMan.GetComponent<ClockworkRobeInvisEnchantComponent>(item).Duration = duration;
                    break;
                case "ArmorHarden":
                    entMan.GetComponent<ClockworkArmorHardenEnchantComponent>(item).Duration = duration;
                    originalArmor = entMan.GetComponent<ArmorComponent>(item).Modifiers;
                    break;
                case "GlovesFastpunch":
                    var punch = entMan.GetComponent<ClockworkGlovesFastpunchEnchantComponent>(item);
                    punch.Duration = duration;
                    punch.AttackRateMultiplier = 4.5f;
                    break;
                case "GlovesFire":
                    entMan.GetComponent<ClockworkGlovesFireEnchantComponent>(item).Duration = duration;
                    break;
            }

            var activate = new ClockworkActivateEnchantActionEvent { Performer = wearer };
            entMan.EventBus.RaiseLocalEvent(item, activate);
            Assert.That(activate.Handled, Is.True);
            var end = effect switch
            {
                "RobeSpeed" => entMan.GetComponent<ClockworkRobeSpeedBuffComponent>(item).EndTime,
                "RobeInvis" => entMan.GetComponent<ClockworkRobeInvisBuffComponent>(item).EndTime,
                "ArmorHarden" => entMan.GetComponent<ClockworkCuirassHardenBuffComponent>(item).EndTime,
                "GlovesFastpunch" => entMan.GetComponent<ClockworkGlovesFastpunchBuffComponent>(item).EndTime,
                _ => entMan.GetComponent<ClockworkGlovesFireBuffComponent>(item).EndTime,
            };
            Assert.That(end - timing.CurTime, Is.EqualTo(duration));
            if (effect == "RobeSpeed")
                Assert.That(entMan.GetComponent<MovementSpeedModifierComponent>(wearer).CurrentSprintSpeed, Is.EqualTo(originalSpeed * 1.8f).Within(0.01f));
            if (effect == "GlovesFastpunch")
            {
                var rate = new GetMeleeAttackRateEvent(wearer, 1f, 1f, wearer);
                entMan.EventBus.RaiseLocalEvent(wearer, ref rate);
                Assert.That(rate.Multipliers, Is.EqualTo(4.5f));
            }
        });

        await pair.RunSeconds(0.5f);
        await server.WaitAssertion(() => Assert.That(HasBuff(), Is.True));
        if (disenchant)
        {
            await server.WaitPost(() => Assert.That(server.System<ItemEnchantSystem>().TryDisenchant(
                (item, entMan.GetComponent<ActiveItemEnchantComponent>(item)), wearer), Is.True));
            await pair.RunTicksSync(2);
        }
        else
        {
            await pair.RunSeconds(0.8f);
        }

        await server.WaitAssertion(() =>
        {
            Assert.That(HasBuff(), Is.False);
            Assert.That(entMan.HasComponent<UnremoveableComponent>(item), Is.True);
            Assert.That(entMan.GetComponent<StealthComponent>(wearer), Is.SameAs(originalStealth));
            Assert.That(originalStealth.Enabled, Is.False);
            stealthSystem.SetEnabled(wearer, true, originalStealth);
            Assert.That(stealthSystem.GetVisibility(wearer, originalStealth), Is.EqualTo(0.25f).Within(0.001f));
            Assert.That(entMan.GetComponent<MovementSpeedModifierComponent>(wearer).CurrentSprintSpeed, Is.EqualTo(originalSpeed).Within(0.01f));
            var slot = effect.StartsWith("Gloves") ? "gloves" : "outerClothing";
            Assert.That(inventory.TryGetSlotEntity(wearer, slot, out var equipped), Is.True);
            Assert.That(equipped, Is.EqualTo(item));
            if (effect == "ArmorHarden")
                Assert.That(entMan.GetComponent<ArmorComponent>(item).Modifiers, Is.SameAs(originalArmor));
            if (effect == "GlovesFastpunch")
            {
                var rate = new GetMeleeAttackRateEvent(wearer, 1f, 1f, wearer);
                entMan.EventBus.RaiseLocalEvent(wearer, ref rate);
                Assert.That(rate.Multipliers, Is.EqualTo(1f));
            }
        });
        await pair.CleanReturnAsync();
    }

    private static void AssertSoundExists(SoundSpecifier spec, IPrototypeManager protoMan, IResourceManager resMan)
    {
        switch (spec)
        {
            case SoundPathSpecifier pathSpec:
                Assert.That(resMan.ContentFileExists(pathSpec.Path), Is.True, $"Missing audio file {pathSpec.Path}");
                break;
            case SoundCollectionSpecifier colSpec:
                Assert.That(colSpec.Collection, Is.Not.Null);
                Assert.That(protoMan.TryIndex(colSpec.Collection!.Value, out var colProto), Is.True, $"Missing sound collection {colSpec.Collection}");
                Assert.That(colProto!.PickFiles, Is.Not.Empty);
                foreach (var file in colProto.PickFiles)
                    Assert.That(resMan.ContentFileExists(file), Is.True, $"Missing audio file {file} in collection {colSpec.Collection}");
                break;
            default:
                Assert.Fail($"Unexpected SoundSpecifier type: {spec.GetType()}");
                break;
        }
    }
}
