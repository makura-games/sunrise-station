using Content.Shared._Sunrise.TimeDilation;
using System;
using System.Collections.Generic;
using System.Linq;
using Robust.Shared.Audio.Components;
using System.Numerics;
using Content.Server._Sunrise.ClockworkCult;
using Content.Server.Body.Systems;
using Content.Server.Power.EntitySystems;
using Content.Shared._Sunrise.ClockworkCult;
using Content.Shared._Sunrise.ClockworkCult.Arsenal;
using Content.Shared._Sunrise.ClockworkCult.Arsenal.Components;
using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared._Sunrise.ClockworkCult.ItemEnchant;
using Content.Shared._Sunrise.Disguise;
using Content.Shared._Sunrise.ItemEnchant;
using Content.Shared._Sunrise.RadialSelector;
using Content.Shared.ActionBlocker;
using Content.Shared.Actions;
using Content.Shared.Armor;
using Content.Shared.Atmos.Components;
using Content.Shared.Bible.Components;
using Content.Shared.Body.Components;
using Content.Shared.Body.Systems;
using Content.Shared.Buckle;
using Content.Shared.Buckle.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Clothing.Components;
using Content.Shared.Clothing.EntitySystems;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.Doors.Components;
using Content.Shared.Doors.Systems;
using Content.Shared.Emp;
using Content.Shared.Eye.Blinding.Components;
using Content.Shared.Flash.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Interaction.Components;
using Content.Shared.Interaction.Events;
using Content.Shared.Inventory;
using Content.Shared.Lock;
using Content.Shared.Maps;
using Content.Shared.Mind;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Systems;
using Content.Shared.Overlays;
using Content.Shared.Power.EntitySystems;
using Content.Shared.Projectiles;
using Content.Shared.Stacks;
using Content.Shared.StatusEffectNew;
using Content.Shared.Stealth;
using Content.Shared.Stealth.Components;
using Content.Shared.Storage.Components;
using Content.Shared.Stunnable;
using Content.Shared.Throwing;
using Content.Shared.Toggleable;
using Content.Shared.Vehicle.Systems;
using Content.Shared.Weapons.Hitscan.Components;
using Content.Shared.Weapons.Hitscan.Events;
using Content.Shared.Weapons.Melee;
using Content.Shared.Weapons.Melee.Events;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Events;
using Content.Shared.Weapons.Reflect;
using Content.Shared.Wieldable;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;
using ServerUserInterfaceSystem = Robust.Server.GameObjects.UserInterfaceSystem;

namespace Content.IntegrationTests.Tests._Sunrise.ClockworkCult;

[TestFixture]
public sealed class ClockworkMagicAndArsenalTest
{
    [TestPrototypes]
    private const string ReconstructionPenaltyPrototypes = """
- type: entityEffect
  id: SunriseTestClockworkReconstructionPenalty
  effects:
  - !type:SunriseContentsEffect
    blacklist:
      components: [ClockworkCultist, BibleUser]
    effects:
    - !type:SunriseEmpTarget
      energy: 1000
      duration: 2
  - !type:ModifyParalysis
    type: Add
    time: 5
""";

    [TestCase("SunriseAltarCredence", "Table")]
    [TestCase("SunriseAltarCredence", "TableReinforced")]
    [TestCase("SunriseRatvarWorkshop", "TableGlass")]
    [TestCase("SunriseRatvarWorkshop", "TableReinforcedGlass")]
    [TestCase("SunriseCogscarabFabricator", "TableFancyBlack")]
    [TestCase("SunriseClockworkSlab", "PlushieHuman")]
    [TestCase("SunriseClockworkSlab", "PlushieMoth")]
    [TestCase("SunriseClockworkSlab", "PlushieVox")]
    [TestCase("SunriseClockworkSlab", "PlushieSlime")]
    public async Task ExpandedDisguiseRestoresOriginal(string originalPrototype, string mask)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var disguise = server.System<DisguiseSystem>();
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var target = em.SpawnEntity(originalPrototype, map.GridCoords);
            var meta = em.GetComponent<MetaDataComponent>(target);
            var name = meta.EntityName;
            Assert.That(disguise.TryDisguise(target, "ChairWood"), Is.False);
            for (var i = 0; i < 2; i++)
            {
                Assert.That(disguise.TryDisguise(target, mask), Is.True);
                Assert.That(meta.EntityPrototype?.ID, Is.EqualTo(originalPrototype));
                Assert.That(disguise.TryRevealDisguise(target), Is.True);
                Assert.That(meta.EntityName, Is.EqualTo(name));
            }
        });

        await pair.CleanReturnAsync();
    }

    private static readonly EntProtoId SlabProtoId = "SunriseClockworkSlab";
    private static readonly EntProtoId ShardProtoId = "SunriseStrangeShard";
    private static readonly EntProtoId AltarProtoId = "SunriseAltarCredence";
    private static readonly EntProtoId BeaconProtoId = "SunriseHeraldsBeacon";
    private static readonly EntProtoId DomeProtoId = "SunriseClockworkTimeStopDome";
    private static readonly EntProtoId MidasActionProtoId = "ActionClockworkMidasTouch";
    private static readonly EntProtoId SpearProtoId = "SunriseRatvarianSpear";
    private static readonly EntProtoId HammerProtoId = "SunriseClockHammer";
    private static readonly EntProtoId SwordProtoId = "SunriseClockSword";
    private static readonly EntProtoId BucklerProtoId = "SunriseBrassBuckler";
    private static readonly EntProtoId RobeProtoId = "SunriseClockworkRobe";
    private static readonly EntProtoId CuirassProtoId = "SunriseClockworkCuirass";
    private static readonly EntProtoId GauntletsProtoId = "SunriseClockworkGauntlets";
    private static readonly EntProtoId VisorProtoId = "SunriseJudicialVisor";

    [TestCase(true, false)]
    [TestCase(true, true)]
    [TestCase(false, false)]
    public async Task ThrownBucklerOnlyDamagesNonCultists(bool cultist, bool fullHands)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        var damage = server.System<DamageableSystem>();
        float before = 0, after = 0;
        var handsPrepared = !fullHands;

        await server.WaitPost(() =>
        {
            var thrower = em.SpawnEntity("MobHuman", map.GridCoords);
            em.AddComponent<ClockworkCultistComponent>(thrower);
            var target = em.SpawnEntity("MobHuman", map.GridCoords.Offset(new Vector2(2, 0)));
            if (cultist)
                em.AddComponent<ClockworkCultistComponent>(target);
            if (fullHands)
            {
                var hands = server.System<SharedHandsSystem>();
                var first = hands.TryPickupAnyHand(target, em.SpawnEntity("Paper", map.GridCoords));
                var second = hands.TryPickupAnyHand(target, em.SpawnEntity("Paper", map.GridCoords));
                handsPrepared = first && second;
            }

            var targetDamage = em.GetComponent<DamageableComponent>(target);
            before = damage.GetPositiveDamage((target, targetDamage)).GetTotal().Float();
            var buckler = em.SpawnEntity(BucklerProtoId, map.GridCoords);
            var thrown = em.AddComponent<ThrownItemComponent>(buckler);
            thrown.Thrower = thrower;
            server.System<ThrownItemSystem>().ThrowCollideInteraction(thrown, buckler, target);
            after = damage.GetPositiveDamage((target, targetDamage)).GetTotal().Float();
        });
        await server.WaitAssertion(() =>
        {
            Assert.That(handsPrepared, Is.True);
            if (cultist)
                Assert.That(after, Is.EqualTo(before), "Бросок баклера не должен ранить союзника даже при занятых руках.");
            else
                Assert.That(after, Is.GreaterThan(before), "Защита союзников не должна отменять урон по противнику.");
        });
        await pair.CleanReturnAsync();
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task BrassBucklerBreaksFromDirectAndBlockedDamage(bool blocking)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        var damage = server.System<DamageableSystem>();
        EntityUid buckler = default, holder = default;
        var initialDamage = false;

        await server.WaitPost(() =>
        {
            buckler = em.SpawnEntity(BucklerProtoId, map.GridCoords);
            if (blocking)
            {
                holder = em.SpawnEntity("MobHuman", map.GridCoords);
                em.AddComponent<ClockworkCultistComponent>(holder);
                server.System<SharedHandsSystem>().TryPickupAnyHand(holder, buckler);
            }
            initialDamage = damage.TryChangeDamage(buckler,
                new DamageSpecifier { DamageDict = { ["Blunt"] = 379 } },
                ignoreResistances: true, ignoreVariance: true);
        });
        await server.WaitAssertion(() =>
        {
            Assert.That(initialDamage, Is.True, "Баклер должен получать повреждения.");
            Assert.That(em.EntityExists(buckler), Is.True, "Баклер должен выдерживать урон ниже порога разрушения.");
            Assert.That(damage.GetPositiveDamage((buckler, em.GetComponent<DamageableComponent>(buckler)))
                .GetTotal().Float(), Is.EqualTo(379));
            if (blocking)
                Assert.That(server.System<SharedHandsSystem>().IsHolding(holder, buckler, out _), Is.True);
        });
        await server.WaitPost(() =>
        {
            damage.TryChangeDamage(blocking ? holder : buckler,
                new DamageSpecifier { DamageDict = { ["Blunt"] = blocking ? 4 : 1 } },
                ignoreVariance: true);
        });
        await pair.RunTicksSync(2);
        await server.WaitAssertion(() => Assert.That(em.EntityExists(buckler), Is.False,
            "При исчерпании прочности баклер должен разрушаться, в том числе от блокирования."));
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ThrownItemLeavesTimeDomeWhenChangingMap()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        var otherMap = await pair.CreateTestMap();
        var transforms = server.System<SharedTransformSystem>();
        var throwing = server.System<ThrowingSystem>();
        EntityUid item = default;

        await server.WaitAssertion(() =>
        {
            var dome = em.SpawnEntity(DomeProtoId, map.GridCoords);
            em.GetComponent<TimeDilationFieldComponent>(dome).ProjectileSpeedMultiplier = 0f;
            item = em.SpawnEntity("Crowbar", map.GridCoords);
            Assert.That(throwing.TryThrow(item, new Vector2(6f, 0f)), Is.True);
        });

        await pair.RunSeconds(0.25f);

        await server.WaitAssertion(() =>
        {
            Assert.That(em.HasComponent<TimeDilatedPhysicsComponent>(item), Is.True);
            Assert.That(em.HasComponent<ThrownItemComponent>(item), Is.True);
            Assert.That(em.GetComponent<PhysicsComponent>(item).BodyType, Is.EqualTo(BodyType.Static));
            transforms.SetCoordinates(item, otherMap.GridCoords);
        });

        await pair.RunSeconds(0.15f);

        await server.WaitAssertion(() =>
        {
            Assert.That(em.HasComponent<TimeDilatedPhysicsComponent>(item), Is.False);
            var body = em.GetComponent<PhysicsComponent>(item);
            Assert.That(body.BodyType, Is.Not.EqualTo(BodyType.Static));
            Assert.That(body.LinearVelocity.X, Is.GreaterThan(0f));
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// Проверяет 6 чар плиты (Stun, Knock, Heal, Reform, Hide, Teleport), ожог не-культиста и отмену чаннелинга при деконверсии.
    /// </summary>
    [Test]
    public async Task SlabEnchantsDisguiseAndTeleportTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var cultistSys = server.System<ClockworkCultistSystem>();
        var enchantSys = server.System<ClockworkItemEnchantSystem>();
        var handsSys = server.System<SharedHandsSystem>();
        var statusSys = server.System<StatusEffectsSystem>();
        var damageSys = server.System<DamageableSystem>();
        var mobStateSys = server.System<MobStateSystem>();
        var doorSys = server.System<SharedDoorSystem>();
        var powerSys = server.System<SharedPowerReceiverSystem>();
        var uiSys = server.System<ServerUserInterfaceSystem>();
        var disguiseSys = server.System<DisguiseSystem>();
        var xformSys = server.System<SharedTransformSystem>();
        var mapSys = server.System<SharedMapSystem>();
        var tiles = server.ResolveDependency<ITileDefinitionManager>();
        var map = await pair.CreateTestMap();
        var coords = new EntityCoordinates(map.Grid, 0.5f, 0.5f);

        EntityUid cultist = default, slab = default, airlock = default, solidWall = default, victim = default;
        EntityUid altar = default, beacon = default, sampleFalseWall = default, channelSlab = default, deconvertedUser = default;
        EntityCoordinates blinkCoords = default;

        await server.WaitAssertion(() =>
        {
            ClockworkTestSetup.EnsureFloor(mapSys, tiles, map.Grid, map.GridCoords, 5);
            cultist = em.SpawnEntity("MobHuman", coords);
            Assert.That(cultistSys.TryConvertCultist(cultist, giveConversionItem: false), Is.True);

            // Ожог не-культиста при попытке поднять плиту и защита от спама.
            var outsider = em.SpawnEntity("MobHuman", coords.Offset(new Vector2(1, 0)));
            slab = em.SpawnEntity(SlabProtoId, coords);
            Assert.That(handsSys.TryPickupAnyHand(outsider, slab), Is.False);
            var dmgAfterFirst = damageSys.GetAllDamage(outsider).GetTotal().Float();
            Assert.That(dmgAfterFirst, Is.GreaterThan(0f));
            Assert.That(handsSys.TryPickupAnyHand(outsider, slab), Is.False);
            Assert.That(damageSys.GetAllDamage(outsider).GetTotal().Float(), Is.EqualTo(dmgAfterFirst).Within(0.01f));
            em.DeleteEntity(outsider);

            Assert.That(handsSys.TryPickupAnyHand(cultist, slab), Is.True);
            airlock = em.SpawnEntity("Airlock", coords.Offset(new Vector2(-1, 0)));
            powerSys.SetNeedsPower(airlock, false);
            solidWall = em.SpawnEntity("WallSolid", coords.Offset(new Vector2(0, -1)));
        });

        await pair.RunTicksSync(3);

        await server.WaitAssertion(() =>
        {
            // 1. SlabStun.
            victim = em.SpawnEntity("MobHuman", coords.Offset(new Vector2(1, 0)));
            Assert.That(enchantSys.TryApplyEnchant(slab, "ClockworkEnchantSlabStun", cultist), Is.True);
            em.EventBus.RaiseLocalEvent(slab, new AfterInteractEvent(cultist, slab, victim, em.GetComponent<TransformComponent>(victim).Coordinates, true));
            Assert.That(statusSys.TryGetStatusEffect(victim, "StatusEffectMuted", out _), Is.True);
            Assert.That(statusSys.TryGetStatusEffect(victim, "StatusEffectRatvarianLanguage", out _), Is.True);

            var chaplain = em.SpawnEntity("MobHuman", coords.Offset(new Vector2(1, 0)));
            em.EnsureComponent<BibleUserComponent>(chaplain);
            Assert.That(enchantSys.TryApplyEnchant(slab, "ClockworkEnchantSlabStun", cultist), Is.True);
            em.EventBus.RaiseLocalEvent(slab, new AfterInteractEvent(cultist, slab, chaplain, em.GetComponent<TransformComponent>(chaplain).Coordinates, true));
            Assert.That(statusSys.TryGetStatusEffect(chaplain, "StatusEffectMuted", out _), Is.False);

            // 2. SlabKnock: заболченный шлюз и запертый шкаф.
            var boltComp = em.GetComponent<DoorBoltComponent>(airlock);
            doorSys.SetBoltsDown((airlock, boltComp), true);
            Assert.That(enchantSys.TryApplyEnchant(slab, "ClockworkEnchantSlabKnock", cultist), Is.True);
            em.EventBus.RaiseLocalEvent(slab, new AfterInteractEvent(cultist, slab, airlock, em.GetComponent<TransformComponent>(airlock).Coordinates, true));
            Assert.That(boltComp.BoltsDown, Is.False);
            Assert.That(em.GetComponent<DoorComponent>(airlock).State, Is.Not.EqualTo(DoorState.Closed));

            var locker = em.SpawnEntity("LockerCaptain", coords.Offset(new Vector2(-1, 1)));
            Assert.That(enchantSys.TryApplyEnchant(slab, "ClockworkEnchantSlabKnock", cultist), Is.True);
            em.EventBus.RaiseLocalEvent(slab, new AfterInteractEvent(cultist, slab, locker, em.GetComponent<TransformComponent>(locker).Coordinates, true));
            Assert.That(em.GetComponent<LockComponent>(locker).Locked, Is.False);
            Assert.That(em.GetComponent<EntityStorageComponent>(locker).Open, Is.True);

            // 3. SlabHeal: лечит урон и кровотечение культисту, отказывает боргу и мёртвому.
            var wounded = em.SpawnEntity("MobHuman", coords.Offset(new Vector2(0, 1)));
            Assert.That(cultistSys.TryConvertCultist(wounded, giveConversionItem: false), Is.True);
            damageSys.TryChangeDamage(wounded, new DamageSpecifier { DamageDict = { ["Blunt"] = 50, ["Heat"] = 50 } }, ignoreResistances: true);
            var woundedBlood = em.GetComponent<BloodstreamComponent>(wounded);
            server.System<BloodstreamSystem>().TryModifyBleedAmount((wounded, woundedBlood), 50f);
            Assert.That(enchantSys.TryApplyEnchant(slab, "ClockworkEnchantSlabHeal", cultist), Is.True);
            var woundedBluntBefore = damageSys.GetAllDamage(wounded).DamageDict["Blunt"].Float();
            var woundedHeatBefore = damageSys.GetAllDamage(wounded).DamageDict["Heat"].Float();
            em.EventBus.RaiseLocalEvent(slab, new AfterInteractEvent(cultist, slab, wounded, em.GetComponent<TransformComponent>(wounded).Coordinates, true));
            Assert.That(woundedBlood.BleedAmount, Is.Zero);
            Assert.That(damageSys.GetAllDamage(wounded).DamageDict["Blunt"].Float(), Is.EqualTo(Math.Max(0, woundedBluntBefore - 30)).Within(0.01f));
            Assert.That(damageSys.GetAllDamage(wounded).DamageDict["Heat"].Float(), Is.EqualTo(Math.Max(0, woundedHeatBefore - 30)).Within(0.01f));

            var deadCultist = em.SpawnEntity("MobHuman", coords.Offset(new Vector2(0, 1)));
            Assert.That(cultistSys.TryConvertCultist(deadCultist, giveConversionItem: false), Is.True);
            mobStateSys.ChangeMobState(deadCultist, MobState.Dead);
            Assert.That(enchantSys.TryApplyEnchant(slab, "ClockworkEnchantSlabHeal", cultist), Is.True);
            var healDead = new AfterInteractEvent(cultist, slab, deadCultist, em.GetComponent<TransformComponent>(deadCultist).Coordinates, true);
            em.EventBus.RaiseLocalEvent(slab, healDead);
            Assert.That(healDead.Handled, Is.False);

            // 4. SlabReform: усиленная стена отклоняется, обычная и ржавая становятся SunriseWallSolidFalse.
            var reinforced = em.SpawnEntity("WallReinforced", coords.Offset(new Vector2(1, -1)));
            Assert.That(enchantSys.TryApplyEnchant(slab, "ClockworkEnchantSlabReform", cultist), Is.True);
            var reformReinforced = new AfterInteractEvent(cultist, slab, reinforced, em.GetComponent<TransformComponent>(reinforced).Coordinates, true);
            em.EventBus.RaiseLocalEvent(slab, reformReinforced);
            Assert.That(reformReinforced.Handled, Is.False);

            em.EventBus.RaiseLocalEvent(slab, new AfterInteractEvent(cultist, slab, solidWall, em.GetComponent<TransformComponent>(solidWall).Coordinates, true));
            Assert.That(em.Deleted(solidWall) || em.IsQueuedForDeletion(solidWall), Is.True);

            var rusted = em.SpawnEntity("WallSolidRust", coords.Offset(new Vector2(-1, -2)));
            Assert.That(enchantSys.TryApplyEnchant(slab, "ClockworkEnchantSlabReform", cultist), Is.True);
            em.EventBus.RaiseLocalEvent(slab, new AfterInteractEvent(cultist, slab, rusted, em.GetComponent<TransformComponent>(rusted).Coordinates, true));
            Assert.That(em.Deleted(rusted) || em.IsQueuedForDeletion(rusted), Is.True);

            var query = em.EntityQueryEnumerator<MetaDataComponent>();
            while (query.MoveNext(out var uid, out var meta))
            {
                if (!em.IsQueuedForDeletion(uid) && meta.EntityPrototype?.ID == "SunriseWallSolidFalse")
                {
                    sampleFalseWall = uid;
                    break;
                }
            }
            Assert.That(sampleFalseWall.IsValid(), Is.True);
            var falseDoor = em.GetComponent<DoorComponent>(sampleFalseWall);
            Assert.That(doorSys.TryOpen(sampleFalseWall, falseDoor, user: victim), Is.False);
            Assert.That(doorSys.TryOpen(sampleFalseWall, falseDoor, user: cultist), Is.True);

            // Отмена чаннелинга при потере членства культа (заодно проверяем до конца теста).
            deconvertedUser = em.SpawnEntity("MobHuman", coords);
            Assert.That(cultistSys.TryConvertCultist(deconvertedUser, giveConversionItem: false), Is.True);
            channelSlab = em.SpawnEntity(SlabProtoId, coords);
            Assert.That(handsSys.TryPickupAnyHand(deconvertedUser, channelSlab), Is.True);
            enchantSys.StartEnchantingItem(deconvertedUser, (channelSlab, em.GetComponent<EnchantableItemComponent>(channelSlab)), "ClockworkEnchantSlabStun");
            em.RemoveComponent<ClockworkCultistComponent>(deconvertedUser);
        });

        await pair.RunSeconds(1.2f);

        await server.WaitAssertion(() =>
        {
            var falseDoor = em.GetComponent<DoorComponent>(sampleFalseWall);
            Assert.That(falseDoor.State, Is.EqualTo(DoorState.Open));
            var wallCoords = em.GetComponent<TransformComponent>(sampleFalseWall).Coordinates;
            var blockingMob = em.SpawnEntity("MobHuman", wallCoords);
            Assert.That(doorSys.TryClose(sampleFalseWall, falseDoor, user: cultist), Is.False);
            em.DeleteEntity(blockingMob);
            em.SpawnEntity(AltarProtoId, wallCoords);
            Assert.That(doorSys.TryClose(sampleFalseWall, falseDoor, user: cultist), Is.True);

            // 5. SlabHide: маскировка алтаря с изоляцией UiKey, сохранение при лечении и самомаскировка плиты.
            altar = em.SpawnEntity(AltarProtoId, coords.Offset(new Vector2(-1, -1)));
            beacon = em.SpawnEntity(BeaconProtoId, coords.Offset(new Vector2(-2, 0)));
            Assert.That(enchantSys.TryApplyEnchant(slab, "ClockworkEnchantSlabHide", cultist), Is.True);
            em.EventBus.RaiseLocalEvent(slab, new AfterInteractEvent(cultist, slab, altar, em.GetComponent<TransformComponent>(altar).Coordinates, true));

            Assert.That(uiSys.TryGetUiState<RadialSelectorBuiState>(slab, ClockworkMagicUiKey.Disguise, out var disguiseState), Is.True);
            var disguiseChoice = disguiseState!.PersonalEntries[em.GetNetEntity(cultist)]
                .Single(entry => entry.PrototypeId == "TableBrass").Id;
            em.EventBus.RaiseLocalEvent(slab, new RadialSelectorSelectedMessage(disguiseChoice)
            {
                Actor = cultist,
                UiKey = RadialSelectorUiKey.Key,
            });
            Assert.That(disguiseSys.IsDisguised(altar), Is.False);

            em.EventBus.RaiseLocalEvent(slab, new RadialSelectorSelectedMessage("invalid-choice")
            {
                Actor = cultist,
                UiKey = ClockworkMagicUiKey.Disguise,
            });
            Assert.That(disguiseSys.IsDisguised(altar), Is.False);

            em.EventBus.RaiseLocalEvent(slab, new RadialSelectorSelectedMessage(disguiseChoice)
            {
                Actor = cultist,
                UiKey = ClockworkMagicUiKey.Disguise,
            });
            Assert.That(disguiseSys.IsDisguised(altar), Is.True);

            var healing = new DamageSpecifier { DamageDict = { ["Blunt"] = -5 } };
            var healedEv = new DamageDealtEvent(healing, null, false);
            em.EventBus.RaiseLocalEvent(altar, ref healedEv);
            Assert.That(disguiseSys.IsDisguised(altar), Is.True);

            var foreignItem = em.SpawnEntity("Crowbar", coords);
            em.EventBus.RaiseLocalEvent(altar, new InteractUsingEvent(cultist, foreignItem, altar, em.GetComponent<TransformComponent>(altar).Coordinates));
            Assert.That(disguiseSys.IsDisguised(altar), Is.True);

            // Плита раскрывает структуру независимо от выбранных чар и не расходует их заряд.
            Assert.That(enchantSys.TryApplyEnchant(slab, "ClockworkEnchantSlabStun", cultist), Is.True);
            var activeEnchant = em.GetComponent<ActiveItemEnchantComponent>(slab);
            var chargesBeforeReveal = activeEnchant.RemainingCharges;
            var altarCoords = em.GetComponent<TransformComponent>(altar).Coordinates;
            var revealWithSlab = new InteractUsingEvent(cultist, slab, altar, altarCoords);
            em.EventBus.RaiseLocalEvent(altar, revealWithSlab);
            Assert.That(revealWithSlab.Handled, Is.True);
            Assert.That(disguiseSys.IsDisguised(altar), Is.False);
            Assert.That(em.GetComponent<ActiveItemEnchantComponent>(slab), Is.SameAs(activeEnchant));
            Assert.That(activeEnchant.RemainingCharges, Is.EqualTo(chargesBeforeReveal));

            // Библия капеллана раскрывает повторно замаскированный Алтарь на выбранном тайле.
            Assert.That(disguiseSys.TryDisguise(altar, "TableBrass"), Is.True);
            var revealingChaplain = em.SpawnEntity("MobHuman", altarCoords.Offset(new Vector2(0, 0.75f)));
            em.EnsureComponent<BibleUserComponent>(revealingChaplain);
            var bible = em.SpawnEntity("Bible", em.GetComponent<TransformComponent>(revealingChaplain).Coordinates);
            var revealWithBible = new AfterInteractEvent(revealingChaplain, bible, altar, altarCoords, true);
            em.EventBus.RaiseLocalEvent(bible, revealWithBible);
            Assert.That(revealWithBible.Handled, Is.True);
            Assert.That(disguiseSys.IsDisguised(altar), Is.False);

            // Самомаскировка плиты + восстановление Strap/EntityName на обычной маскировке.
            Assert.That(enchantSys.TryApplyEnchant(slab, "ClockworkEnchantSlabHide", cultist), Is.True);
            em.EventBus.RaiseLocalEvent(slab, new UseInHandEvent(cultist));
            Assert.That(disguiseSys.IsDisguised(slab), Is.True);
            em.EventBus.RaiseLocalEvent(slab, new InteractUsingEvent(cultist, foreignItem, slab, em.GetComponent<TransformComponent>(slab).Coordinates));
            Assert.That(disguiseSys.IsDisguised(slab), Is.True);
            em.EventBus.RaiseLocalEvent(slab, new UseInHandEvent(cultist));
            Assert.That(disguiseSys.IsDisguised(slab), Is.False);

            var chair = em.SpawnEntity("ChairWood", coords);
            var chairDisguise = em.AddComponent<DisguisableComponent>(chair);
            chairDisguise.DisguisePrototypes.Add("TableWood");
            var strap = em.GetComponent<StrapComponent>(chair);
            server.System<SharedBuckleSystem>().StrapSetEnabled(chair, false, strap);
            Assert.That(disguiseSys.TryDisguise(chair, "TableWood"), Is.True);
            Assert.That(disguiseSys.TryRevealDisguise(chair), Is.True);
            Assert.That(strap.Enabled, Is.False);

            // 6. SlabTeleport: алтари вместо маяков, блок стеной, телепорт на открытую клетку.
            Assert.That(enchantSys.TryApplyEnchant(slab, "ClockworkEnchantSlabTeleport", cultist), Is.True);
            em.EventBus.RaiseLocalEvent(slab, new UseInHandEvent(cultist));
            Assert.That(uiSys.TryGetUiState<RadialSelectorBuiState>(slab, ClockworkMagicUiKey.Teleport, out var tpState), Is.True);
            Assert.That(tpState!.PersonalEntries[em.GetNetEntity(cultist)].Any(e => e.PrototypeId == AltarProtoId), Is.True);
            Assert.That(tpState.PersonalEntries[em.GetNetEntity(cultist)].Any(e => e.PrototypeId == BeaconProtoId), Is.False);

            em.SpawnEntity("WallSolid", coords.Offset(new Vector2(0, 2)));
            var blockedBlink = new AfterInteractEvent(cultist, slab, null, coords.Offset(new Vector2(0, 4)), canReach: false);
            em.EventBus.RaiseLocalEvent(slab, blockedBlink);
            Assert.That(blockedBlink.Handled, Is.False);

            blinkCoords = coords.Offset(new Vector2(4, 0));
            var openBlink = new AfterInteractEvent(cultist, slab, null, blinkCoords, canReach: false);
            em.EventBus.RaiseLocalEvent(slab, openBlink);
            Assert.That(openBlink.Handled, Is.True);
        });

        await pair.RunSeconds(3.5f);

        await server.WaitAssertion(() =>
        {
            Assert.That(em.HasComponent<ClockworkTeleportChannelingComponent>(cultist), Is.False);
            Assert.That(Vector2.Distance(xformSys.GetMapCoordinates(cultist).Position, xformSys.ToMapCoordinates(blinkCoords).Position),
                Is.LessThan(0.25f));
            Assert.That(em.HasComponent<ActiveItemEnchantComponent>(channelSlab), Is.False);
        });

        await pair.CleanReturnAsync();
    }

    [TestCase(false, false, false)]
    [TestCase(true, false, false)]
    [TestCase(false, true, false)]
    [TestCase(true, false, true)]
    public async Task HitscanTravelsThroughTimeDilationField(bool freeze, bool interceptInside, bool secondField)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var transforms = server.System<SharedTransformSystem>();
        var damage = server.System<DamageableSystem>();
        var map = await pair.CreateTestMap();
        var center = new EntityCoordinates(map.Grid, 0.5f, 0.5f);
        EntityUid dome = default, pulse = default, outside = default, inside = default;
        EntityUid secondDome = default;
        Vector2 entry = default;

        float expectedDamage = 0f;
        (float Negative, float Positive) previousVariance = default;

        float StructuralDamage(EntityUid uid) =>
            damage.GetAllDamage(uid).DamageDict.TryGetValue("Structural", out var value) ? value.Float() : 0f;

        void FireLaser(EntityCoordinates from)
        {
            var gun = em.SpawnEntity(null, from);
            var laser = em.SpawnEntity("RedLaser", MapCoordinates.Nullspace);
            em.GetComponent<HitscanBasicRaycastComponent>(laser).MaxDistance = 9f;
            em.GetComponent<HitscanBasicDamageComponent>(laser).Damage =
                new DamageSpecifier { DamageDict = { ["Structural"] = 14 } };

            var trace = new HitscanTraceEvent
            {
                FromCoordinates = em.GetComponent<TransformComponent>(gun).Coordinates,
                Gun = gun,
                ShotDirection = Vector2.UnitX,
            };
            em.EventBus.RaiseLocalEvent(laser, ref trace);
            em.DeleteEntity(laser);
        }

        await server.WaitAssertion(() =>
        {
            previousVariance = (damage.NegativeVariance, damage.PositiveVariance);
            damage.NegativeVariance = damage.PositiveVariance = 0f;
            ClockworkTestSetup.EnsureFloor(server.System<SharedMapSystem>(),
                server.ResolveDependency<ITileDefinitionManager>(), map.Grid, center, 6);
            dome = em.SpawnEntity(DomeProtoId, center);
            var field = em.GetComponent<TimeDilationFieldComponent>(dome);
            field.Radius = 2f;
            field.ProjectileSpeedMultiplier = freeze ? 0f : 0.08f;
            outside = em.SpawnEntity("WallSolid", center.Offset(new Vector2(3f, 0f)));
            if (secondField)
            {
                secondDome = em.SpawnEntity(DomeProtoId, center.Offset(new Vector2(3f, 0f)));
                var second = em.GetComponent<TimeDilationFieldComponent>(secondDome);
                second.Radius = 0.6f;
                second.ProjectileSpeedMultiplier = 0f;
            }
        });

        await pair.RunSeconds(0.25f);
        await server.WaitAssertion(() =>
        {
            var control = em.SpawnEntity("WallSolid", center.Offset(new Vector2(3f, 3f)));
            FireLaser(center.Offset(new Vector2(-4f, 3f)));
            expectedDamage = StructuralDamage(control);
            Assert.That(expectedDamage, Is.GreaterThan(0f));

            FireLaser(center.Offset(new Vector2(-4f, 0f)));

            var query = em.EntityQueryEnumerator<TimeDilatedHitscanComponent>();
            Assert.That(query.MoveNext(out pulse, out var state), Is.True);
            Assert.That(state!.RemainingDistance, Is.EqualTo(7f).Within(0.001f));
            Assert.That(StructuralDamage(outside), Is.Zero);
            entry = transforms.GetMapCoordinates(pulse).Position;
        });

        await pair.RunSeconds(0.3f);

        await server.WaitAssertion(() =>
        {
            var position = transforms.GetMapCoordinates(pulse).Position;
            if (freeze)
            {
                Assert.That(position, Is.EqualTo(entry));
                em.DeleteEntity(dome);
            }
            else
            {
                Assert.That(position.X, Is.GreaterThan(entry.X));
            }

            Assert.That(StructuralDamage(outside), Is.Zero);
            if (interceptInside)
                inside = em.SpawnEntity("WallSolid", center);
        });

        if (secondField)
        {
            await pair.RunSeconds(0.1f);
            await server.WaitAssertion(() =>
            {
                var query = em.EntityQueryEnumerator<TimeDilatedHitscanComponent>();
                Assert.That(query.MoveNext(out pulse, out var state), Is.True);
                Assert.That(state!.RemainingDistance, Is.EqualTo(2.6f).Within(0.001f));
                Assert.That(StructuralDamage(outside), Is.Zero);
                em.DeleteEntity(secondDome);
            });
        }

        await pair.RunSeconds(2.5f);

        await server.WaitAssertion(() =>
        {
            Assert.That(em.EntityExists(pulse), Is.False);
            var victim = interceptInside ? inside : outside;
            Assert.That(StructuralDamage(victim), Is.EqualTo(expectedDamage));
            if (interceptInside)
                Assert.That(StructuralDamage(outside), Is.Zero);
            (damage.NegativeVariance, damage.PositiveVariance) = previousVariance;
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// Проверяет купол остановки времени (замедление и восстановление движения) и волну реконструкции осколка.
    /// </summary>
    [Test]
    public async Task TimeStopDomeAndShardReconstructionTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var cultistSys = server.System<ClockworkCultistSystem>();
        var enchantSys = server.System<ClockworkItemEnchantSystem>();
        var handsSys = server.System<SharedHandsSystem>();
        var damageSys = server.System<DamageableSystem>();
        var solutionSys = server.System<SharedSolutionContainerSystem>();
        var movementSpeedSys = server.System<MovementSpeedModifierSystem>();
        var physicsSys = server.System<SharedPhysicsSystem>();
        var invSys = server.System<InventorySystem>();
        var batterySys = server.System<BatterySystem>();
        var vehicle = server.System<VehicleSystem>();
        var mindSys = server.System<SharedMindSystem>();
        var mapSys = server.System<SharedMapSystem>();
        var tiles = server.ResolveDependency<ITileDefinitionManager>();
        var map = await pair.CreateTestMap();
        var coords = new EntityCoordinates(map.Grid, 0.5f, 0.5f);

        EntityUid nonCultist = default, cultist = default, wall = default, dome = default, projectile = default;
        EntityUid ghost = default, adminGhost = default;
        EntityUid enemy = default, enemyHeadset = default, enemyCell = default, chaplainHeadset = default, mech = default, pilot = default;
        EntityUid reconstructBorg = default, mouse = default, ian = default, existingClik = default, healingProbe = default;
        float baseWalkSpeed = 0f, bruteBefore = 0f, cellBefore = 0f, clikDmgBefore = 0f;

        await server.WaitAssertion(() =>
        {
            ClockworkTestSetup.EnsureFloor(mapSys, tiles, map.Grid, map.GridCoords, 5);
            nonCultist = em.SpawnEntity("MobHuman", coords.Offset(new Vector2(1, 0)));
            cultist = em.SpawnEntity("MobHuman", coords.Offset(new Vector2(-1, 0)));
            Assert.That(cultistSys.TryConvertCultist(cultist, giveConversionItem: false), Is.True);
            wall = em.SpawnEntity("WallSolid", coords.Offset(new Vector2(0, 1)));

            em.RemoveComponent<Content.Server._Sunrise.Mood.MoodComponent>(nonCultist);
            movementSpeedSys.RefreshMovementSpeedModifiers(nonCultist);
            baseWalkSpeed = em.GetComponent<MovementSpeedModifierComponent>(nonCultist).WalkSpeedModifier;

            ghost = em.SpawnEntity("MobObserver", coords);
            adminGhost = em.SpawnEntity("AdminObserver", coords);
            dome = em.SpawnEntity(DomeProtoId, coords);
            projectile = em.SpawnEntity("BulletPistol", coords.Offset(new Vector2(0, -1)));
            physicsSys.SetLinearVelocity(projectile, new Vector2(0, -3));
        });

        await pair.RunSeconds(0.25f);

        await server.WaitAssertion(() =>
        {
            Assert.That(entManHasSlow(nonCultist), Is.True);
            Assert.That(entManHasSlow(cultist), Is.False);
            Assert.That(em.EntityExists(ghost), Is.True);
            Assert.That(entManHasSlow(ghost), Is.False);
            Assert.That(em.EntityExists(adminGhost), Is.True);
            Assert.That(entManHasSlow(adminGhost), Is.False);
            Assert.That(entManHasSlow(wall), Is.False);
            Assert.That(em.HasComponent<TimeDilatedPhysicsComponent>(projectile), Is.True);
            var projPhys = em.GetComponent<PhysicsComponent>(projectile);
            Assert.That(projPhys.BodyType, Is.EqualTo(BodyType.Dynamic));

            em.DeleteEntity(dome);
            Assert.That(entManHasSlowOrFrozenCleared(projectile, projPhys), Is.True);

            bool entManHasSlow(EntityUid e) => em.HasComponent<TimeDilationComponent>(e);
            bool entManHasSlowOrFrozenCleared(EntityUid p, PhysicsComponent ph) =>
                !em.HasComponent<TimeDilatedPhysicsComponent>(p) && ph.LinearVelocity.Y < -1.5f;
        });

        await pair.RunSeconds(0.6f);

        await server.WaitAssertion(() =>
        {
            Assert.That(em.HasComponent<TimeDilationComponent>(nonCultist), Is.False);
            Assert.That(em.GetComponent<MovementSpeedModifierComponent>(nonCultist).WalkSpeedModifier, Is.EqualTo(baseWalkSpeed).Within(0.001f));

            // Реконструкция осколка: хил, EMP снэпшот, защита капеллана/меха, конверсия борга и животных с умом.
            damageSys.TryChangeDamage(cultist, new DamageSpecifier { DamageDict = { ["Blunt"] = 45, ["Heat"] = 45 } }, ignoreResistances: true);
            bruteBefore = damageSys.GetAllDamage(cultist).DamageDict["Blunt"].Float();
            var blood = em.GetComponent<BloodstreamComponent>(cultist);
            server.System<BloodstreamSystem>().TryModifyBleedAmount((cultist, blood), 50f);

            enemy = em.SpawnEntity("MobHuman", coords.Offset(new Vector2(1, 1)));
            var chaplain = em.SpawnEntity("MobHuman", coords.Offset(new Vector2(-1, 1)));
            em.EnsureComponent<BibleUserComponent>(chaplain);
            enemyHeadset = em.SpawnEntity("ClothingHeadsetService", coords);
            chaplainHeadset = em.SpawnEntity("ClothingHeadsetService", coords);
            invSys.TryEquip(enemy, enemyHeadset, "ears", force: true);
            invSys.TryEquip(chaplain, chaplainHeadset, "ears", force: true);
            enemyCell = em.SpawnEntity("PowerCellHigh", coords);
            handsSys.TryPickupAnyHand(enemy, enemyCell);
            cellBefore = batterySys.GetCharge(enemyCell).Charge;

            mech = em.SpawnEntity("MechRipley", coords.Offset(new Vector2(2, 1)));
            pilot = em.SpawnEntity("MobHuman", coords);
            Assert.That(vehicle.TryEnter(mech, pilot), Is.True);

            reconstructBorg = em.SpawnEntity("BorgChassisSelectable", coords.Offset(new Vector2(2, 0)));
            mouse = em.SpawnEntity("MobMouse", coords.Offset(new Vector2(-2, 0)));
            em.RemoveComponent<Content.Server.NPC.HTN.HTNComponent>(mouse);
            var (mouseMind, _) = mindSys.CreateMind(null, "MouseMind");
            mindSys.TransferTo(mouseMind, mouse, ghostCheckOverride: true);
            ian = em.SpawnEntity("MobCorgiIan", coords.Offset(new Vector2(-1, -1)));
            em.RemoveComponent<Content.Server.NPC.HTN.HTNComponent>(ian);
            var (ianMind, _) = mindSys.CreateMind(null, "IanMind");
            mindSys.TransferTo(ianMind, ian, ghostCheckOverride: true);
            existingClik = em.SpawnEntity("SunriseMobClockworkIan", coords.Offset(new Vector2(0, -1)));
            em.RemoveComponent<Content.Server.NPC.HTN.HTNComponent>(existingClik);
            damageSys.TryChangeDamage(existingClik, new DamageSpecifier { DamageDict = { ["Blunt"] = 25 } }, ignoreResistances: true);
            clikDmgBefore = damageSys.GetTotalDamage(existingClik).Float();

            // Бюджет проверяем на простом Damageable без периодических эффектов организма.
            healingProbe = em.SpawnEntity(null, coords.Offset(new Vector2(-2, -2)));
            em.AddComponent<ClockworkAnimalComponent>(healingProbe);
            em.AddComponent<MobStateComponent>(healingProbe);
            em.AddComponent<DamageableComponent>(healingProbe);
            em.AddComponent<InjurableComponent>(healingProbe);
            damageSys.SetDamage((healingProbe, null),
                new DamageSpecifier { DamageDict = { ["Blunt"] = 45, ["Heat"] = 45 } });
            var shard = em.SpawnEntity(ShardProtoId, coords);
            Assert.That(handsSys.TryPickupAnyHand(cultist, shard), Is.True);
            Assert.That(enchantSys.TryApplyEnchant(shard, "ClockworkEnchantShardReconstruct", cultist), Is.True);
            var shardComp = em.GetComponent<ClockworkShardComponent>(shard);
            shardComp.ReconstructionPenalty = "SunriseTestClockworkReconstructionPenalty";

            var crushEv = new UseInHandEvent(cultist);
            em.EventBus.RaiseLocalEvent(shard, crushEv);
            Assert.That(crushEv.Handled, Is.True);
            Assert.That(enchantSys.TryUseShardInHand((shard, shardComp), cultist), Is.False);
            bruteBefore = damageSys.GetAllDamage(cultist).DamageDict["Blunt"].Float();

            // Изменяем настройки осколка после запуска — волна должна использовать снэпшот.
            shardComp.ReconstructionPenalty = "SunriseClockworkReconstructionPenalty";
            shardComp.ReconstructionEffect = "SunriseClockworkBasicHealing";
        });

        await pair.RunSeconds(2.3f);

        await server.WaitAssertion(() =>
        {
            Assert.That(damageSys.GetAllDamage(cultist).DamageDict["Blunt"].Float(), Is.LessThan(bruteBefore));
            Assert.That(damageSys.GetAllDamage(healingProbe).DamageDict["Blunt"].Float(), Is.EqualTo(5f).Within(0.01f));
            Assert.That(damageSys.GetAllDamage(healingProbe).DamageDict["Heat"].Float(), Is.EqualTo(5f).Within(0.01f));
            var blood = em.GetComponent<BloodstreamComponent>(cultist);
            Assert.That(blood.BleedAmount, Is.Zero);
            solutionSys.TryGetSolution(cultist, blood.BloodSolutionName, out _, out var bloodSol);
            Assert.That(bloodSol!.GetTotalPrototypeQuantity("Epinephrine").Float(), Is.GreaterThan(0f));

            Assert.That(batterySys.GetCharge(enemyCell).Charge, Is.EqualTo(cellBefore - 1000).Within(0.01f));
            Assert.That(em.HasComponent<EmpDisabledComponent>(enemyHeadset), Is.True);
            Assert.That(em.HasComponent<EmpDisabledComponent>(chaplainHeadset), Is.False);
            Assert.That(em.HasComponent<ClockworkMechComponent>(mech), Is.False);
            Assert.That(vehicle.TryGetOperator(mech, out _), Is.True);

            Assert.That(em.HasComponent<ClockworkCultistComponent>(reconstructBorg), Is.True);
            Assert.That(em.EntityExists(mouse), Is.False);
            Assert.That(em.EntityExists(ian), Is.False);
            Assert.That(damageSys.GetTotalDamage(existingClik).Float(), Is.LessThan(clikDmgBefore));
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// Проверяет маршрутизацию PrepareClockworkMagic, изоляцию меню чар по акторам/предметам, защиту чужого RadialSelector и Midas Touch.
    /// </summary>
    [Test]
    public async Task EnchantMenuIsolationAndMidasTouchTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var cultists = server.System<ClockworkCultistSystem>();
        var enchant = server.System<ClockworkItemEnchantSystem>();
        var hands = server.System<SharedHandsSystem>();
        var stackSys = server.System<SharedStackSystem>();
        var actions = server.System<SharedActionsSystem>();
        var ui = server.System<ServerUserInterfaceSystem>();
        var selector = server.System<RadialSelectorSystem>();
        var map = await pair.CreateTestMap();
        var coords = map.GridCoords;

        await server.WaitAssertion(() =>
        {
            // 1. PrepareClockworkMagic: с пола запрещено, в активной руке открывает чары, при пустой руке держит KeepOpenOnSelect.
            var actor1 = em.SpawnEntity("MobHuman", coords);
            var actor2 = em.SpawnEntity("MobHuman", coords);
            Assert.That(cultists.TryConvertCultist(actor1, giveConversionItem: false), Is.True);
            Assert.That(cultists.TryConvertCultist(actor2, giveConversionItem: false), Is.True);

            var source1 = em.SpawnEntity(SlabProtoId, coords);
            var source2 = em.SpawnEntity(SlabProtoId, coords);
            var slab = em.SpawnEntity(SlabProtoId, coords);
            var shard = em.SpawnEntity(ShardProtoId, coords);
            var shard2 = em.SpawnEntity(ShardProtoId, coords);
            Assert.That(enchant.CanEnchant(slab, "ClockworkEnchantSlabStun", actor1, quiet: true), Is.False);

            var actionUid = em.GetComponent<ClockworkCultistComponent>(actor1).PrepareMagicAction!.Value;
            Assert.That(enchant.TryPrepareMagic(actor1, actionUid), Is.True);
            Assert.That(ui.TryGetUiState<RadialSelectorBuiState>(actionUid, RadialSelectorUiKey.Key, out var topState), Is.True);
            Assert.That(topState!.PersonalEntries[em.GetNetEntity(actor1)].Any(e =>
                e.Text == Robust.Shared.Localization.Loc.GetString("clockwork-magic-midas-touch")), Is.True);

            Assert.That(hands.TryPickupAnyHand(actor1, slab), Is.True);
            Assert.That(enchant.TryPrepareMagic(actor1, actionUid), Is.True);
            Assert.That(ui.TryGetUiState<RadialSelectorBuiState>(slab, RadialSelectorUiKey.Key, out var slabState), Is.True);
            var slabChoices = slabState!.PersonalEntries[em.GetNetEntity(actor1)];
            Assert.That(slabChoices, Is.Not.Empty);
            Assert.That(slabChoices.All(e => e.Icon != null && !e.KeepOpenOnSelect), Is.True);

            // 2. Изоляция меню по акторам на общем источнике и закрытие только при сбросе нужного предмета.
            Assert.That(hands.TryPickupAnyHand(actor1, shard), Is.True);
            Assert.That(hands.TryPickupAnyHand(actor2, shard2), Is.True);
            enchant.OpenEnchantSelectionMenu(source1, (slab, em.GetComponent<EnchantableItemComponent>(slab)), actor1);
            enchant.OpenEnchantSelectionMenu(source1, (shard2, em.GetComponent<EnchantableItemComponent>(shard2)), actor2);
            Assert.That(ui.TryGetUiState<RadialSelectorBuiState>(source1, RadialSelectorUiKey.Key, out var beforeReopen), Is.True);
            var actor2Choices = beforeReopen!.PersonalEntries[em.GetNetEntity(actor2)];
            enchant.OpenEnchantSelectionMenu(source2, (shard, em.GetComponent<EnchantableItemComponent>(shard)), actor1);
            enchant.OpenEnchantSelectionMenu(source1, (slab, em.GetComponent<EnchantableItemComponent>(slab)), actor1);

            Assert.That(ui.TryGetUiState<RadialSelectorBuiState>(source1, RadialSelectorUiKey.Key, out var sharedState), Is.True);
            Assert.That(sharedState!.PersonalEntries[em.GetNetEntity(actor1)].Select(e => e.Text),
                Is.EquivalentTo(slabChoices.Select(e => e.Text)));
            Assert.That(sharedState.PersonalEntries[em.GetNetEntity(actor2)],
                Is.EqualTo(actor2Choices));

            Assert.That(hands.TryDrop(actor1, slab), Is.True);
            Assert.That(ui.IsUiOpen(source1, RadialSelectorUiKey.Key, actor1), Is.False);
            Assert.That(ui.IsUiOpen(source1, RadialSelectorUiKey.Key, actor2), Is.True);
            Assert.That(ui.IsUiOpen(source2, RadialSelectorUiKey.Key, actor1), Is.True);

            // 3. Не-культист с чужим RadialSelector ("midas_touch") не перехватывается.
            var outsider = em.SpawnEntity("MobHuman", coords);
            var foreign = em.SpawnEntity("Crowbar", coords);
            em.EnsureComponent<RadialSelectorComponent>(foreign);
            ui.SetUi(foreign, RadialSelectorUiKey.Key, new InterfaceData("RadialSelectorBoundUserInterface"));
            selector.SetPersonalEntries(foreign, outsider, new List<RadialSelectorEntry> { new("midas_touch", "Foreign") });
            ui.OpenUi(foreign, RadialSelectorUiKey.Key, outsider);
            em.EventBus.RaiseLocalEvent(foreign, new RadialSelectorSelectedMessage("midas_touch")
            {
                Actor = outsider,
                UiKey = RadialSelectorUiKey.Key,
            });
            Assert.That(ui.IsUiOpen(foreign, RadialSelectorUiKey.Key, outsider), Is.True);

            // 4. Midas Touch: переключение ауры, сталь -> латунь, пласталь -> латунь, латунь -> отмена без списания и "cog" -> SunriseIntegrationCog.
            var midasAction = actions.AddAction(actor1, MidasActionProtoId)!.Value;
            em.EventBus.RaiseLocalEvent(actor1, new ClockworkMidasTouchActionEvent { Performer = actor1, Action = (midasAction, null!) });
            var aura = hands.EnumerateHeld(actor1).First(h => em.HasComponent<SunriseTouchSpellMidasComponent>(h));
            em.EventBus.RaiseLocalEvent(actor1, new ClockworkMidasTouchActionEvent { Performer = actor1, Action = (midasAction, null!) });
            Assert.That(em.IsQueuedForDeletion(aura), Is.True);
            Assert.That(em.Deleted(midasAction), Is.False);
            em.DeleteEntity(aura);

            em.EventBus.RaiseLocalEvent(actor1, new ClockworkMidasTouchActionEvent { Performer = actor1, Action = (midasAction, null!) });
            aura = hands.EnumerateHeld(actor1).First(h => em.HasComponent<SunriseTouchSpellMidasComponent>(h));
            var steel = em.SpawnEntity("SheetSteel1", coords);
            var steelStack = em.GetComponent<StackComponent>(steel);
            stackSys.SetCount((steel, steelStack), 12);
            Assert.That(enchant.TryApplyMidasTouch(aura, steel, actor1), Is.True);
            Assert.That(steelStack.Count, Is.LessThan(12));
            Assert.That(em.IsQueuedForDeletion(aura), Is.True);

            hands.TryDrop(actor1, shard);
            var plasteel = em.SpawnEntity("SheetPlasteel1", coords);
            stackSys.SetCount((plasteel, em.GetComponent<StackComponent>(plasteel)), 2);
            var midas2 = em.SpawnEntity("SunriseTouchSpellMidas", coords);
            Assert.That(hands.TryPickupAnyHand(actor1, midas2), Is.True);
            Assert.That(enchant.TryApplyMidasTouch(midas2, plasteel, actor1), Is.True);
            Assert.That(em.IsQueuedForDeletion(midas2), Is.True);
            hands.TryDrop(actor1, midas2);
            em.DeleteEntity(midas2);

            var brass = em.SpawnEntity("SheetBrass1", coords);
            var brassStack = em.GetComponent<StackComponent>(brass);
            stackSys.SetCount((brass, brassStack), 2);
            var midas3 = em.SpawnEntity("SunriseTouchSpellMidas", coords);
            Assert.That(hands.TryPickupAnyHand(actor1, midas3), Is.True);
            var midas3Comp = em.GetComponent<SunriseTouchSpellMidasComponent>(midas3);
            Assert.That(enchant.TryApplyMidasTouch((midas3, midas3Comp), brass, actor1), Is.True);
            ui.CloseUi(midas3, ClockworkMagicUiKey.MidasChoice, actor1);
            Assert.That(brassStack.Count, Is.EqualTo(2));
            Assert.That(em.IsQueuedForDeletion(midas3), Is.False);

            Assert.That(enchant.TryApplyMidasTouch((midas3, midas3Comp), brass, actor1), Is.True);
            em.EventBus.RaiseLocalEvent(midas3, new RadialSelectorSelectedMessage("cog")
            {
                Actor = actor1,
                UiKey = ClockworkMagicUiKey.MidasChoice,
            });
            Assert.That(brassStack.Count, Is.EqualTo(1));
            Assert.That(em.IsQueuedForDeletion(midas3), Is.True);
            Assert.That(em.EntityQuery<IntegrationCogItemComponent>(), Is.Not.Empty);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// Проверяет оружие арсенала и их чары: копьё (Confuse + перехват союзником), молот (Crush), меч (Swordsman + Bloodshed), баклер (Flash).
    /// </summary>
    [Test]
    public async Task ArsenalWeaponsAndEnchantsTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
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
            var cultist = em.SpawnEntity("MobHuman", coords);
            var ally = em.SpawnEntity("MobHuman", coords);
            var victim = em.SpawnEntity("MobHuman", coords);
            var chaplain = em.SpawnEntity("MobHuman", coords);
            var borg = em.SpawnEntity("BorgChassisSelectable", coords);
            Assert.That(cultistSys.TryConvertCultist(cultist, giveConversionItem: false), Is.True);
            Assert.That(cultistSys.TryConvertCultist(ally, giveConversionItem: false), Is.True);
            em.EnsureComponent<BibleUserComponent>(chaplain);

            // 1. Копьё: Confuse (игнорирует BibleUser), перехват броска союзником без урона.
            spear = em.SpawnEntity(SpearProtoId, coords);
            Assert.That(handsSys.TryPickupAnyHand(cultist, spear), Is.True);
            Assert.That(enchantSys.TryApplyEnchant(spear, "ClockworkEnchantSpearConfuse", cultist), Is.True);
            Assert.That(CountConfuseSounds(), Is.Zero);
            em.EventBus.RaiseLocalEvent(spear, new MeleeHitEvent([victim], cultist, spear, new(), null) { IsHit = false });
            Assert.That(em.GetComponent<ActiveItemEnchantComponent>(spear).RemainingCharges, Is.EqualTo(1));
            Assert.That(statusSys.TryGetStatusEffect(victim, "StatusEffectSeeingRainbow", out _), Is.False);
            em.EventBus.RaiseLocalEvent(spear, new MeleeHitEvent([victim], cultist, spear, new(), null));
            Assert.That(em.GetComponent<ActiveItemEnchantComponent>(spear).RemainingCharges, Is.EqualTo(1));
            Assert.That(statusSys.TryGetStatusEffect(victim, "StatusEffectSeeingRainbow", out _), Is.False);
            Assert.That(wieldSys.TryWield(spear, cultist), Is.True);
            em.EventBus.RaiseLocalEvent(spear, new MeleeHitEvent(new List<EntityUid> { chaplain }, cultist, spear, new(), null));
            Assert.That(statusSys.TryGetStatusEffect(chaplain, "StatusEffectSeeingRainbow", out _), Is.False);
            Assert.That(em.HasComponent<ActiveItemEnchantComponent>(spear), Is.False);
            Assert.That(CountConfuseSounds(), Is.Zero);

            Assert.That(enchantSys.TryApplyEnchant(spear, "ClockworkEnchantSpearConfuse", cultist), Is.True);
            var secondVictim = em.SpawnEntity("MobHuman", coords);
            em.EventBus.RaiseLocalEvent(spear, new MeleeHitEvent([ally, borg, victim, secondVictim], cultist, spear, new(), null));
            Assert.That(statusSys.TryGetStatusEffect(victim, "StatusEffectSeeingRainbow", out _), Is.True);
            Assert.That(statusSys.TryGetStatusEffect(secondVictim, "StatusEffectSeeingRainbow", out _), Is.False);
            Assert.That(em.HasComponent<ActiveItemEnchantComponent>(spear), Is.False);
            Assert.That(CountConfuseSounds(), Is.EqualTo(1));
            em.EventBus.RaiseLocalEvent(spear, new MeleeHitEvent([victim, secondVictim], cultist, spear, new(), null));
            Assert.That(CountConfuseSounds(), Is.EqualTo(1));

            Assert.That(wieldSys.TryUnwield(spear, cultist), Is.True);
            handsSys.TryDrop(cultist, spear);
            var allyDmgBefore = damageSys.GetTotalDamage(ally);
            var thrownComp = em.EnsureComponent<ThrownItemComponent>(spear);
            thrownComp.Thrower = cultist;
            thrownSys.ThrowCollideInteraction(thrownComp, spear, ally);
            Assert.That(damageSys.GetTotalDamage(ally), Is.EqualTo(allyDmgBefore));
            Assert.That(handsSys.IsHolding(ally, spear, out _), Is.True);
            handsSys.TryDrop(ally, spear);

            // При занятых руках общий перехват также защищает от урона и останавливает копьё.
            var leftItem = em.SpawnEntity("Paper", coords);
            var rightItem = em.SpawnEntity("Paper", coords);
            Assert.That(handsSys.TryPickupAnyHand(ally, leftItem), Is.True);
            Assert.That(handsSys.TryPickupAnyHand(ally, rightItem), Is.True);
            var fullHandsThrow = em.EnsureComponent<ThrownItemComponent>(spear);
            fullHandsThrow.Thrower = cultist;
            thrownSys.ThrowCollideInteraction(fullHandsThrow, spear, ally);
            Assert.That(damageSys.GetTotalDamage(ally), Is.EqualTo(allyDmgBefore));
            Assert.That(handsSys.IsHolding(ally, spear, out _), Is.False);
            handsSys.TryDrop(ally, leftItem);
            handsSys.TryDrop(ally, rightItem);


            // 2. Молот: Crush (бонус урон + нокдаун).
            var hammer = em.SpawnEntity(HammerProtoId, coords);
            Assert.That(handsSys.TryPickupAnyHand(cultist, hammer), Is.True);
            Assert.That(wieldSys.TryWield(hammer, cultist), Is.True);
            Assert.That(enchantSys.TryApplyEnchant(hammer, "ClockworkEnchantHammerCrush", cultist), Is.True);
            var dmgBefore = damageSys.GetTotalDamage(victim);
            em.EventBus.RaiseLocalEvent(hammer, new MeleeHitEvent(new List<EntityUid> { victim }, cultist, hammer, new(), null));
            Assert.That(damageSys.GetTotalDamage(victim), Is.GreaterThan(dmgBefore));
            Assert.That(em.HasComponent<KnockedDownComponent>(victim), Is.True);

            var throwTarget = em.SpawnEntity("MobHuman", coords.Offset(new Vector2(2, 0)));
            Assert.That(enchantSys.TryApplyEnchant(hammer, "ClockworkEnchantHammerKnockoff", cultist), Is.True);
            em.EventBus.RaiseLocalEvent(hammer, new MeleeHitEvent([ally, throwTarget], cultist, hammer, new(), null));
            Assert.That(em.GetComponent<PhysicsComponent>(throwTarget).LinearVelocity.X, Is.GreaterThan(0));
            Assert.That(em.HasComponent<ActiveItemEnchantComponent>(hammer), Is.False);
            handsSys.TryDrop(cultist, hammer);

            // 3. Меч: Swordsman (ускорение, сохранение чужого Unremoveable) и Bloodshed.
            var sword = em.SpawnEntity(SwordProtoId, coords);
            Assert.That(handsSys.TryPickupAnyHand(cultist, sword), Is.True);
            var baseAttackRate = em.GetComponent<MeleeWeaponComponent>(sword).AttackRate;
            em.EnsureComponent<UnremoveableComponent>(sword);
            Assert.That(enchantSys.TryApplyEnchant(sword, "ClockworkEnchantSwordSwordsman", cultist), Is.True);
            var swordAct = em.GetComponent<ClockworkEnchantActivatableComponent>(sword);
            Assert.That(actionsSys.GetActions(cultist).Any(a => a.Owner == swordAct.ActionEntity), Is.True);
            em.EventBus.RaiseLocalEvent(sword, new UseInHandEvent(cultist));
            Assert.That(em.GetComponent<MeleeWeaponComponent>(sword).AttackRate, Is.GreaterThan(baseAttackRate));
            arsenalSys.EndSwordsmanBuff((sword, em.GetComponent<ClockworkSwordsmanBuffComponent>(sword)), deductCharge: true, notify: false);
            Assert.That(em.HasComponent<UnremoveableComponent>(sword), Is.True);
            Assert.That(em.GetComponent<MeleeWeaponComponent>(sword).AttackRate, Is.EqualTo(baseAttackRate).Within(0.01f));

            Assert.That(enchantSys.TryApplyEnchant(sword, "ClockworkEnchantSwordBloodshed", cultist), Is.True);
            em.EventBus.RaiseLocalEvent(sword, new MeleeHitEvent(new List<EntityUid> { victim }, cultist, sword, new(), null));
            Assert.That(em.GetComponent<BloodstreamComponent>(victim).BleedAmount, Is.GreaterThan(0f));
            handsSys.TryDrop(cultist, sword);

            // 4. Баклер: Flash слепит людей, игнорирует культиста и борга.
            var bystander = em.SpawnEntity("MobHuman", coords);
            var bucklerHolder = em.SpawnEntity("MobHuman", coords);
            Assert.That(cultistSys.TryConvertCultist(bucklerHolder, giveConversionItem: false), Is.True);
            var buckler = em.SpawnEntity(BucklerProtoId, coords);
            Assert.That(handsSys.TryPickupAnyHand(bucklerHolder, buckler), Is.True);
            Assert.That(enchantSys.TryApplyEnchant(buckler, "ClockworkEnchantBucklerFlash", bucklerHolder), Is.True);
            em.EventBus.RaiseLocalEvent(buckler, new UseInHandEvent(bucklerHolder));
            Assert.That(statusSys.TryGetStatusEffect(bystander, "StatusEffectSeeingRainbow", out _), Is.True);
            Assert.That(statusSys.TryGetStatusEffect(ally, "StatusEffectSeeingRainbow", out _), Is.False);
            Assert.That(statusSys.TryGetStatusEffect(borg, "StatusEffectSeeingRainbow", out _), Is.False);

            var pushTarget = em.SpawnEntity("MobHuman", coords.Offset(new Vector2(2, 0)));
            Assert.That(enchantSys.TryApplyEnchant(buckler, "ClockworkEnchantBucklerPushoff", bucklerHolder), Is.True);
            em.EventBus.RaiseLocalEvent(buckler, new MeleeHitEvent([pushTarget], bucklerHolder, buckler, new(), null));
            Assert.That(em.HasComponent<KnockedDownComponent>(pushTarget), Is.True);
            Assert.That(statusSys.TryGetStatusEffect(pushTarget, "StatusEffectSeeingRainbow", out _), Is.True);
            Assert.That(em.GetComponent<PhysicsComponent>(pushTarget).LinearVelocity.X, Is.GreaterThan(0));
            Assert.That(em.HasComponent<ActiveItemEnchantComponent>(buckler), Is.False);
        });

        await pair.RunTicksSync(2);

        await server.WaitAssertion(() =>
            Assert.That(em.GetComponent<EmbeddableProjectileComponent>(spear).EmbedOnThrow, Is.True));

        await pair.CleanReturnAsync();

        int CountConfuseSounds()
        {
            var count = 0;
            var query = em.EntityQueryEnumerator<AudioComponent>();
            while (query.MoveNext(out var audio))
            {
                if (audio.FileName == "/Audio/_Sunrise/ClockworkCult/cult_spell.ogg")
                    count++;
            }
            return count;
        }
    }

    /// <summary>
    /// Проверяет носимый арсенал (роба, кираса, перчатки, визор), истечение чар и их снятие с сохранением чужих состояний.
    /// </summary>
    [Test]
    public async Task ArsenalWearablesAndVisorTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var cultistSys = server.System<ClockworkCultistSystem>();
        var enchantSys = server.System<ClockworkItemEnchantSystem>();
        var itemEnchantSys = server.System<ItemEnchantSystem>();
        var invSys = server.System<InventorySystem>();
        var damageSys = server.System<DamageableSystem>();
        var statusSys = server.System<StatusEffectsSystem>();
        var stealthSys = server.System<SharedStealthSystem>();
        var moveSpeedSys = server.System<MovementSpeedModifierSystem>();
        var map = await pair.CreateTestMap();
        var coords = map.GridCoords;
        var shortDuration = TimeSpan.FromSeconds(0.4);

        EntityUid cultist = default, target = default, robe = default, cuirass = default, gloves = default;
        float baseSpeed = 0f;
        DamageModifierSet origArmor = null!;

        await server.WaitAssertion(() =>
        {
            cultist = em.SpawnEntity("MobHuman", coords);
            target = em.SpawnEntity("MobHuman", coords);
            Assert.That(cultistSys.TryConvertCultist(cultist, giveConversionItem: false), Is.True);
            em.RemoveComponent<Content.Server._Sunrise.Mood.MoodComponent>(cultist);
            moveSpeedSys.RefreshMovementSpeedModifiers(cultist);
            baseSpeed = em.GetComponent<MovementSpeedModifierComponent>(cultist).CurrentSprintSpeed;

            // 1. Роба: Speed (откат при снятии/истечении), Invis (сброс атакой/выстрелом, сохранность чужого Stealth/Unremoveable), капюшон.
            robe = em.SpawnEntity(RobeProtoId, coords);
            Assert.That(invSys.TryEquip(cultist, robe, "outerClothing", force: true), Is.True);
            em.EnsureComponent<UnremoveableComponent>(robe);
            var existingStealth = em.EnsureComponent<StealthComponent>(cultist);
            stealthSys.SetEnabled(cultist, false, existingStealth);
            stealthSys.SetVisibility(cultist, 0.25f, existingStealth);

            Assert.That(enchantSys.TryApplyEnchant(robe, "ClockworkEnchantRobeInvis", cultist), Is.True);
            em.EventBus.RaiseLocalEvent(robe, new ClockworkActivateEnchantActionEvent { Performer = cultist });
            Assert.That(em.HasComponent<ClockworkRobeInvisBuffComponent>(robe), Is.True);

            var dummyGun = em.SpawnEntity(null, coords);
            var gunComp = em.EnsureComponent<GunComponent>(dummyGun);
            em.EventBus.RaiseLocalEvent(cultist, new SelfBeforeGunShotEvent(cultist, (dummyGun, gunComp), new()));
            Assert.That(em.HasComponent<ClockworkRobeInvisBuffComponent>(robe), Is.False);
            Assert.That(em.HasComponent<UnremoveableComponent>(robe), Is.True);
            Assert.That(existingStealth.Enabled, Is.False);
            em.DeleteEntity(dummyGun);

            em.EventBus.RaiseLocalEvent(robe, new ToggleClothingEvent { Performer = cultist });
            Assert.That(invSys.TryGetSlotEntity(cultist, "head", out _), Is.True);
            em.EventBus.RaiseLocalEvent(robe, new ToggleClothingEvent { Performer = cultist });
            Assert.That(invSys.TryGetSlotEntity(cultist, "head", out _), Is.False);

            // Speed + проверка истечения.
            Assert.That(enchantSys.TryApplyEnchant(robe, "ClockworkEnchantRobeSpeed", cultist), Is.True);
            em.GetComponent<ClockworkRobeSpeedEnchantComponent>(robe).Duration = shortDuration;
            em.EventBus.RaiseLocalEvent(robe, new ClockworkActivateEnchantActionEvent { Performer = cultist });
            Assert.That(em.GetComponent<MovementSpeedModifierComponent>(cultist).CurrentSprintSpeed, Is.GreaterThan(baseSpeed));

            // 2. Визор вершителя: переключение FlashImmunity <-> NightVision.
            var visor = em.SpawnEntity(VisorProtoId, coords);
            Assert.That(invSys.TryEquip(cultist, visor, "eyes", force: true), Is.True);
            Assert.That(em.HasComponent<FlashImmunityComponent>(visor), Is.True);
            em.EventBus.RaiseLocalEvent(visor, new ToggleActionEvent { Performer = cultist });
            Assert.That(em.HasComponent<FlashImmunityComponent>(visor), Is.False);
            Assert.That(em.GetComponent<NightVisionComponent>(visor).Enabled, Is.True);
            em.EventBus.RaiseLocalEvent(visor, new ToggleActionEvent { Performer = cultist });
            Assert.That(em.HasComponent<FlashImmunityComponent>(visor), Is.True);
        });

        await pair.RunSeconds(0.6f);

        await server.WaitAssertion(() =>
        {
            Assert.That(em.HasComponent<ClockworkRobeSpeedBuffComponent>(robe), Is.False);
            Assert.That(em.GetComponent<MovementSpeedModifierComponent>(cultist).CurrentSprintSpeed, Is.EqualTo(baseSpeed).Within(0.01f));
            em.RemoveComponent<UnremoveableComponent>(robe);
            Assert.That(invSys.TryUnequip(cultist, "outerClothing", force: true), Is.True);

            // 3. Кираса: Reflect, Absorb, Harden + TryDisenchant.
            cuirass = em.SpawnEntity(CuirassProtoId, coords);
            Assert.That(invSys.TryEquip(cultist, cuirass, "outerClothing", force: true), Is.True);
            Assert.That(enchantSys.TryApplyEnchant(cuirass, "ClockworkEnchantArmorReflect", cultist), Is.True);
            var shooter = em.SpawnEntity("MobHuman", coords);
            var hitscanEv = new HitScanReflectAttemptEvent(shooter, cuirass, ReflectType.Energy, Vector2.UnitX, false);
            em.EventBus.RaiseLocalEvent(cultist, ref hitscanEv);
            Assert.That(hitscanEv.Reflected, Is.True);

            Assert.That(enchantSys.TryApplyEnchant(cuirass, "ClockworkEnchantArmorAbsorb", cultist), Is.True);
            var hpBefore = damageSys.GetTotalDamage(cultist);
            damageSys.TryChangeDamage(cultist, new DamageSpecifier { DamageDict = { ["Slash"] = 5 } }, origin: shooter);
            Assert.That(damageSys.GetTotalDamage(cultist), Is.EqualTo(hpBefore));
            em.DeleteEntity(shooter);

            origArmor = em.GetComponent<ArmorComponent>(cuirass).Modifiers;
            Assert.That(enchantSys.TryApplyEnchant(cuirass, "ClockworkEnchantArmorHarden", cultist), Is.True);
            var baseHit = new DamageModifyEvent(new DamageSpecifier { DamageDict = { ["Slash"] = 20 } });
            em.EventBus.RaiseLocalEvent(cuirass, new InventoryRelayedEvent<DamageModifyEvent>(baseHit, cultist));
            em.EventBus.RaiseLocalEvent(cuirass, new ClockworkActivateEnchantActionEvent { Performer = cultist });
            Assert.That(em.GetComponent<ArmorComponent>(cuirass).Modifiers, Is.SameAs(origArmor));
            var hardenedHit = new DamageModifyEvent(new DamageSpecifier { DamageDict = { ["Slash"] = 20 } });
            em.EventBus.RaiseLocalEvent(cuirass, new InventoryRelayedEvent<DamageModifyEvent>(hardenedHit, cultist));
            Assert.That(hardenedHit.Damage.GetTotal(), Is.LessThan(baseHit.Damage.GetTotal()));
            Assert.That(itemEnchantSys.TryDisenchant((cuirass, em.GetComponent<ActiveItemEnchantComponent>(cuirass)), cultist), Is.True);
            Assert.That(em.GetComponent<ArmorComponent>(cuirass).Modifiers, Is.SameAs(origArmor));
            var restoredHit = new DamageModifyEvent(new DamageSpecifier { DamageDict = { ["Slash"] = 20 } });
            em.EventBus.RaiseLocalEvent(cuirass, new InventoryRelayedEvent<DamageModifyEvent>(restoredHit, cultist));
            Assert.That(restoredHit.Damage.GetTotal(), Is.EqualTo(baseHit.Damage.GetTotal()));

            // 4. Перчатки: Fastpunch (+ истечение/дизенчант), Stunhand, Fire.
            gloves = em.SpawnEntity(GauntletsProtoId, coords);
            Assert.That(invSys.TryEquip(cultist, gloves, "gloves", force: true), Is.True);
            Assert.That(enchantSys.TryApplyEnchant(gloves, "ClockworkEnchantGlovesFastpunch", cultist), Is.True);
            em.EventBus.RaiseLocalEvent(gloves, new ClockworkActivateEnchantActionEvent { Performer = cultist });
            var unarmedRate = new GetMeleeAttackRateEvent(cultist, 1f, 1f, cultist);
            em.EventBus.RaiseLocalEvent(cultist, ref unarmedRate);
            Assert.That(unarmedRate.Multipliers, Is.GreaterThan(1f));
            Assert.That(itemEnchantSys.TryDisenchant((gloves, em.GetComponent<ActiveItemEnchantComponent>(gloves)), cultist), Is.True);
            var normalRate = new GetMeleeAttackRateEvent(cultist, 1f, 1f, cultist);
            em.EventBus.RaiseLocalEvent(cultist, ref normalRate);
            Assert.That(normalRate.Multipliers, Is.EqualTo(1f));

            Assert.That(enchantSys.TryApplyEnchant(gloves, "ClockworkEnchantGlovesStunhand", cultist), Is.True);
            em.EventBus.RaiseLocalEvent(cultist, new MeleeHitEvent(new List<EntityUid> { target }, cultist, cultist, new(), null));
            Assert.That(statusSys.TryGetStatusEffect(target, SharedStunSystem.StunId, out _), Is.True);

            Assert.That(enchantSys.TryApplyEnchant(gloves, "ClockworkEnchantGlovesFire", cultist), Is.True);
            em.EventBus.RaiseLocalEvent(gloves, new ClockworkActivateEnchantActionEvent { Performer = cultist });
            em.EventBus.RaiseLocalEvent(cultist, new MeleeHitEvent(new List<EntityUid> { target }, cultist, cultist, new(), null));
            Assert.That(em.GetComponent<FlammableComponent>(target).OnFire, Is.True);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// Проверяет, что проверки доступности подбора/экипировки (как при наведении в контекстном меню)
    /// не наносят урон не-культисту, тогда как реальный подбор или надевание применяют штраф.
    /// </summary>
    [Test]
    public async Task NonCultistContextMenuHoverDoesNotDamageTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        var coords = map.GridCoords;
        var handsSys = server.System<SharedHandsSystem>();
        var invSys = server.System<InventorySystem>();
        var damageSys = server.System<DamageableSystem>();

        await server.WaitAssertion(() =>
        {
            var nonCultist = em.SpawnEntity("MobHuman", coords);
            var hammer = em.SpawnEntity(HammerProtoId, coords);
            var robe = em.SpawnEntity(RobeProtoId, coords);
            var damageable = em.GetComponent<DamageableComponent>(nonCultist);

            // Проверки CanPickup / CanEquip (вызываемые контекстным меню) не должны наносить урон.
            _ = handsSys.CanPickupAnyHand(nonCultist, hammer);
            _ = invSys.CanEquip(nonCultist, robe, "outerClothing", out _);
            Assert.That(damageSys.GetPositiveDamage((nonCultist, damageable)).Empty, Is.True);

            // Реальная попытка подбора должна отмениться и нанести штраф.
            Assert.That(handsSys.TryPickupAnyHand(nonCultist, hammer), Is.False);
            Assert.That(handsSys.IsHolding(nonCultist, hammer, out _), Is.False);
            Assert.That(damageSys.GetPositiveDamage((nonCultist, damageable)).Empty, Is.False);

            // Попытка надеть без force должна отклоняться без нанесения урона при проверке.
            Assert.That(invSys.TryEquip(nonCultist, robe, "outerClothing", silent: true, force: false), Is.False);
            Assert.That(invSys.TryGetSlotEntity(nonCultist, "outerClothing", out var equipped), Is.False);
            Assert.That(equipped, Is.Null);
        });

        await pair.CleanReturnAsync();
    }
}
