using Content.Server.NPC.Systems;
using Content.Shared._Sunrise.ClockworkCult.ItemEnchant;
using System.Linq;
using System.Numerics;
using Content.Client._Sunrise.Disguise;
using Content.Client._Sunrise.RadialSelector;
using Content.Server._Sunrise.ClockworkCult;
using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared._Sunrise.ClockworkCult.Systems;
using Content.Shared._Sunrise.Disguise;
using Content.Shared._Sunrise.ItemEnchant;
using Content.Shared._Sunrise.RadialSelector;
using Content.Shared.ActionBlocker;
using Content.Shared.Bible.Components;
using Content.Shared.Body.Components;
using Content.Shared.Body.Systems;
using Content.Shared.Buckle;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.Doors.Components;
using Content.Shared.Doors.Systems;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Interaction.Events;
using Content.Shared.Item;
using Content.Shared.Lock;
using Content.Shared.Maps;
using Content.Shared.Mind;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Systems;
using Content.Shared.Power.EntitySystems;
using Content.Shared.Projectiles;
using Content.Shared.Speech.EntitySystems;
using Content.Shared.StatusEffectNew;
using Content.Shared.Storage.Components;
using Content.Shared.Tools;
using Content.Shared.Tools.Components;
using Content.Shared.Tools.Systems;
using Content.Shared.Weapons.Melee;
using Robust.Client.GameObjects;
using Robust.Server.GameObjects;
using Robust.Shared.Audio;
using Robust.Shared.ContentPack;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Prototypes;
using ServerUserInterfaceSystem = Robust.Server.GameObjects.UserInterfaceSystem;

namespace Content.IntegrationTests.Tests._Sunrise.ClockworkCult;

[TestFixture]
public sealed class ClockworkItemEnchantTest
{
    [TestPrototypes]
    private const string HighBleedingPrototype = """
        - type: entity
          id: SunriseClockworkHighBleedingTestHuman
          parent: MobHuman
          components:
          - type: Bloodstream
            maxBleedAmount: 200
        """;

    private static readonly EntProtoId SlabProtoId = "SunriseClockworkSlab";
    private static readonly EntProtoId ShardProtoId = "SunriseStrangeShard";
    private static readonly EntProtoId AltarProtoId = "SunriseAltarCredence";
    private static readonly EntProtoId BeaconProtoId = "SunriseHeraldsBeacon";
    private static readonly EntProtoId DomeProtoId = "SunriseClockworkTimeStopDome";
    private static readonly ProtoId<ToolQualityPrototype> SlicingQuality = "Slicing";

    [Test]
    public async Task PrototypesUiKeysAndStatusEffectsValidTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var server = pair.Server;
        var client = pair.Client;
        var entMan = server.EntMan;
        var protoMan = server.ProtoMan;
        var resMan = server.ResolveDependency<IResourceManager>();
        var tileDefMan = server.ResolveDependency<ITileDefinitionManager>();
        var uiSys = server.System<ServerUserInterfaceSystem>();
        var cultistSys = server.System<ClockworkCultistSystem>();
        var handsSys = server.System<SharedHandsSystem>();

        var map = await pair.CreateTestMap();
        var coords = map.GridCoords;

        EntityUid player = default;
        EntityUid slab = default;
        EntityUid shard = default;

        await server.WaitAssertion(() =>
        {
            player = entMan.SpawnEntity("MobHuman", coords);
            server.PlayerMan.SetAttachedEntity(pair.Player!, player);
            Assert.That(cultistSys.TryConvertCultist(player, giveConversionItem: false), Is.True);

            slab = entMan.SpawnEntity(SlabProtoId, coords);
            shard = entMan.SpawnEntity(ShardProtoId, coords);
            handsSys.TryPickupAnyHand(player, slab);

            // Проверка UI-ключей на Табличке и Осколке.
            Assert.That(uiSys.HasUi(slab, RadialSelectorUiKey.Key), Is.True);
            Assert.That(uiSys.HasUi(slab, ClockworkMagicUiKey.Key), Is.False);
            Assert.That(uiSys.HasUi(slab, ClockworkMagicUiKey.Teleport), Is.True);
            Assert.That(uiSys.HasUi(slab, ClockworkMagicUiKey.Disguise), Is.True);

            Assert.That(uiSys.HasUi(shard, RadialSelectorUiKey.Key), Is.True);
            Assert.That(uiSys.HasUi(shard, ClockworkMagicUiKey.Key), Is.False);

            // Валидация всех чар Таблички и Осколка.
            var slabEnchantable = entMan.GetComponent<EnchantableItemComponent>(slab);
            var shardEnchantable = entMan.GetComponent<EnchantableItemComponent>(shard);
            Assert.That(slabEnchantable.AllowedEnchants, Is.Not.Null.And.Count.EqualTo(6));
            Assert.That(shardEnchantable.AllowedEnchants, Is.Not.Null.And.Count.EqualTo(3));

            foreach (var enchantId in slabEnchantable.AllowedEnchants!.Concat(shardEnchantable.AllowedEnchants!))
            {
                Assert.That(protoMan.TryIndex(enchantId, out var enchantProto), Is.True, $"Missing ItemEnchantPrototype {enchantId}");
                Assert.That(enchantProto!.PowerCost, Is.EqualTo(0), $"Expected powerCost 0 on {enchantId}");
                Assert.That(enchantProto.ApplySound, Is.Not.Null, $"Missing ApplySound on {enchantId}");
                AssertSoundExists(enchantProto.ApplySound!, protoMan, resMan);
            }

            // Валидация полей ClockworkSlabComponent.
            var slabComp = entMan.GetComponent<ClockworkSlabComponent>(slab);
            Assert.That(protoMan.HasIndex(slabComp.StunEnchant), Is.True);
            Assert.That(protoMan.HasIndex(slabComp.KnockEnchant), Is.True);
            Assert.That(protoMan.HasIndex(slabComp.ReformEnchant), Is.True);
            Assert.That(protoMan.HasIndex(slabComp.TeleportEnchant), Is.True);
            Assert.That(protoMan.HasIndex(slabComp.HealEnchant), Is.True);
            Assert.That(protoMan.HasIndex(slabComp.HideEnchant), Is.True);

            Assert.That(protoMan.HasIndex(slabComp.MutedStatusEffect), Is.True);
            Assert.That(protoMan.HasIndex(slabComp.StutterStatusEffect), Is.True);
            Assert.That(protoMan.HasIndex(slabComp.RatvarianStatusEffect), Is.True);
            Assert.That(protoMan.HasIndex(slabComp.SparkEffectPrototype), Is.True);
            Assert.That(protoMan.HasIndex(slabComp.FalseWallPrototype), Is.True);
            foreach (var wallProto in slabComp.ReformableWallPrototypes)
                Assert.That(protoMan.HasIndex(wallProto), Is.True);

            AssertSoundExists(slabComp.TeleportSound, protoMan, resMan);
            AssertSoundExists(slabComp.KnockSound, protoMan, resMan);
            AssertSoundExists(slabComp.ReformSound, protoMan, resMan);

            // Проверка Disguisable на Табличке.
            Assert.That(entMan.TryGetComponent<DisguisableComponent>(slab, out var slabDisguise), Is.True);
            Assert.That(slabDisguise!.DisguisePrototypes, Is.Not.Empty);
            Assert.That(slabDisguise.RevealOnInteractUsing, Is.False);
            foreach (var plushProto in slabDisguise.DisguisePrototypes)
                Assert.That(protoMan.HasIndex(plushProto), Is.True);

            // Валидация полей ClockworkShardComponent и WorldConversionMapPrototype.
            var shardComp = entMan.GetComponent<ClockworkShardComponent>(shard);
            Assert.That(protoMan.HasIndex(shardComp.EmpEnchant), Is.True);
            Assert.That(protoMan.HasIndex(shardComp.TimeEnchant), Is.True);
            Assert.That(protoMan.HasIndex(shardComp.ReconstructEnchant), Is.True);
            Assert.That(protoMan.HasIndex(shardComp.GolemPrototype), Is.True);
            Assert.That(protoMan.HasIndex(shardComp.TimeDomePrototype), Is.True);
            Assert.That(protoMan.HasIndex(shardComp.ReconstructVisualPrototype), Is.True);
            Assert.That(protoMan.HasIndex(shardComp.EpinephrineReagent), Is.True);

            AssertSoundExists(shardComp.ShatterSound, protoMan, resMan);
            AssertSoundExists(shardComp.ReconstructSound, protoMan, resMan);
            AssertSoundExists(shardComp.ReviveSound, protoMan, resMan);

            Assert.That(protoMan.TryIndex(shardComp.ConversionMap, out var convMap), Is.True);
            Assert.That(convMap!.DefaultFloorTile, Is.Not.Null);
            Assert.That(tileDefMan.TryGetDefinition(convMap.DefaultFloorTile!.Value, out _), Is.True);

            foreach (var targetWall in convMap.WallConversions.Values)
                Assert.That(protoMan.HasIndex(targetWall), Is.True);
            foreach (var targetEnt in convMap.EntityConversions.Values)
                Assert.That(protoMan.HasIndex(targetEnt), Is.True);
            foreach (var targetTag in convMap.TagConversions.Values)
                Assert.That(protoMan.HasIndex(targetTag), Is.True);

            // Открываем меню выбора чар на Табличке через UseInHand.
            var useSlab = new UseInHandEvent(player);
            entMan.EventBus.RaiseLocalEvent(slab, useSlab);
            Assert.That(useSlab.Handled, Is.True);
        });

        await pair.RunTicksSync(5);

        // Проверяем на клиенте, что RadialSelectorBoundUserInterface действительно инстанцирован на Табличке.
        await client.WaitAssertion(() =>
        {
            var cSlab = client.EntMan.GetEntity(entMan.GetNetEntity(slab));
            Assert.That(client.EntMan.TryGetComponent<UserInterfaceComponent>(cSlab, out var cUi), Is.True);
            Assert.That(cUi!.ClientOpenInterfaces.TryGetValue(RadialSelectorUiKey.Key, out var bui), Is.True);
            Assert.That(bui, Is.InstanceOf<RadialSelectorBoundUserInterface>());
        });

        await server.WaitAssertion(() =>
        {
            handsSys.TryDrop(player, slab);
            handsSys.TryPickupAnyHand(player, shard);
            var useShard = new UseInHandEvent(player);
            entMan.EventBus.RaiseLocalEvent(shard, useShard);
            Assert.That(useShard.Handled, Is.True);
        });

        await pair.RunTicksSync(5);

        await client.WaitAssertion(() =>
        {
            var cShard = client.EntMan.GetEntity(entMan.GetNetEntity(shard));
            Assert.That(client.EntMan.TryGetComponent<UserInterfaceComponent>(cShard, out var cUi), Is.True);
            Assert.That(cUi!.ClientOpenInterfaces.TryGetValue(RadialSelectorUiKey.Key, out var bui), Is.True);
            Assert.That(bui, Is.InstanceOf<RadialSelectorBoundUserInterface>());
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task SlabEnchantsDisguiseAndTeleportTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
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
        var tileDefMan = server.ResolveDependency<ITileDefinitionManager>();

        var map = await pair.CreateTestMap();
        var coords = new EntityCoordinates(map.Grid, 0.5f, 0.5f);

        EntityUid cultist = default;
        EntityUid slab = default;
        EntityUid airlock = default;
        EntityUid solidWall = default;
        EntityUid wallToReform = default;
        EntityUid rustedWall = default;
        EntityUid altar = default;
        EntityUid beacon = default;
        EntityUid sampleFalseWall = default;
        EntityUid blockingAltar = default;
        EntityCoordinates blinkCoords = default;

        await server.WaitAssertion(() =>
        {
            ClockworkTestSetup.EnsureFloor(mapSys, tileDefMan, map.Grid, map.GridCoords, radius: 5);

            cultist = entMan.SpawnEntity("MobHuman", coords);
            Assert.That(cultistSys.TryConvertCultist(cultist, giveConversionItem: false), Is.True);

            slab = entMan.SpawnEntity(SlabProtoId, coords);
            Assert.That(handsSys.TryPickupAnyHand(cultist, slab), Is.True);

            airlock = entMan.SpawnEntity("Airlock", coords.Offset(new Vector2(-1f, 0f)));
            powerSys.SetNeedsPower(airlock, false);
            solidWall = entMan.SpawnEntity("WallSolid", coords.Offset(new Vector2(0f, -1f)));
        });

        await pair.RunTicksSync(3);

        await server.WaitAssertion(() =>
        {
            // 1. SlabStun: на не-культисте, капеллане и стене.
            var victim = entMan.SpawnEntity("MobHuman", coords.Offset(new Vector2(1f, 0f)));
            Assert.That(enchantSys.TryApplyEnchant(slab, "ClockworkEnchantSlabStun", cultist), Is.True);

            var stunHit = new AfterInteractEvent(cultist, slab, victim, entMan.GetComponent<TransformComponent>(victim).Coordinates, true);
            entMan.EventBus.RaiseLocalEvent(slab, stunHit);
            Assert.That(stunHit.Handled, Is.True);
            Assert.That(entMan.HasComponent<ActiveItemEnchantComponent>(slab), Is.False);
            Assert.That(statusSys.TryGetStatusEffect(victim, "StatusEffectMuted", out _), Is.True);
            Assert.That(statusSys.TryGetStatusEffect(victim, "StatusEffectStutter", out _), Is.True);
            Assert.That(statusSys.TryGetStatusEffect(victim, "StatusEffectRatvarianLanguage", out _), Is.True);

            var chaplain = entMan.SpawnEntity("MobHuman", coords.Offset(new Vector2(1f, 0f)));
            entMan.EnsureComponent<BibleUserComponent>(chaplain);
            Assert.That(enchantSys.TryApplyEnchant(slab, "ClockworkEnchantSlabStun", cultist), Is.True);

            var chaplainHit = new AfterInteractEvent(cultist, slab, chaplain, entMan.GetComponent<TransformComponent>(chaplain).Coordinates, true);
            entMan.EventBus.RaiseLocalEvent(slab, chaplainHit);
            Assert.That(chaplainHit.Handled, Is.True);
            Assert.That(entMan.HasComponent<ActiveItemEnchantComponent>(slab), Is.False);
            Assert.That(statusSys.TryGetStatusEffect(chaplain, "StatusEffectMuted", out _), Is.False);

            Assert.That(enchantSys.TryApplyEnchant(slab, "ClockworkEnchantSlabStun", cultist), Is.True);
            var wallStun = new AfterInteractEvent(cultist, slab, solidWall, entMan.GetComponent<TransformComponent>(solidWall).Coordinates, true);
            entMan.EventBus.RaiseLocalEvent(slab, wallStun);
            Assert.That(wallStun.Handled, Is.False);
            Assert.That(entMan.HasComponent<ActiveItemEnchantComponent>(slab), Is.True);

            // 2. SlabKnock: заболченный шлюз и запертый шкаф.
            var boltComp = entMan.GetComponent<DoorBoltComponent>(airlock);
            doorSys.SetBoltsDown((airlock, boltComp), true);
            Assert.That(boltComp.BoltsDown, Is.True);

            Assert.That(enchantSys.TryApplyEnchant(slab, "ClockworkEnchantSlabKnock", cultist), Is.True);
            var knockDoor = new AfterInteractEvent(cultist, slab, airlock, entMan.GetComponent<TransformComponent>(airlock).Coordinates, true);
            entMan.EventBus.RaiseLocalEvent(slab, knockDoor);
            Assert.That(knockDoor.Handled, Is.True);
            Assert.That(boltComp.BoltsDown, Is.False);
            Assert.That(entMan.GetComponent<DoorComponent>(airlock).State, Is.Not.EqualTo(DoorState.Closed));
            Assert.That(entMan.HasComponent<ActiveItemEnchantComponent>(slab), Is.False);

            var locker = entMan.SpawnEntity("LockerCaptain", coords.Offset(new Vector2(-1f, 1f)));
            var lockerLock = entMan.GetComponent<LockComponent>(locker);
            var lockerStorage = entMan.GetComponent<EntityStorageComponent>(locker);
            Assert.That(lockerLock.Locked, Is.True);
            Assert.That(lockerStorage.Open, Is.False);

            Assert.That(enchantSys.TryApplyEnchant(slab, "ClockworkEnchantSlabKnock", cultist), Is.True);
            var knockLocker = new AfterInteractEvent(cultist, slab, locker, entMan.GetComponent<TransformComponent>(locker).Coordinates, true);
            entMan.EventBus.RaiseLocalEvent(slab, knockLocker);
            Assert.That(knockLocker.Handled, Is.True);
            Assert.That(lockerLock.Locked, Is.False);
            Assert.That(lockerStorage.Open, Is.True);
            Assert.That(entMan.HasComponent<ActiveItemEnchantComponent>(slab), Is.False);

            // 3. SlabHeal: 30 Brute + 30 Burn на культисте, отказ боргу и мёртвому культисту.
            var woundedCultist = entMan.SpawnEntity("SunriseClockworkHighBleedingTestHuman", coords.Offset(new Vector2(0f, 1f)));
            Assert.That(cultistSys.TryConvertCultist(woundedCultist, giveConversionItem: false), Is.True);
            var wound = new DamageSpecifier();
            wound.DamageDict["Blunt"] = 50;
            wound.DamageDict["Heat"] = 50;
            damageSys.TryChangeDamage(woundedCultist, wound, ignoreResistances: true, ignoreGlobalModifiers: true, ignoreVariance: true);
            Assert.That(damageSys.GetAllDamage(woundedCultist).GetTotal().Float(), Is.EqualTo(100f).Within(0.01f));

            var woundedBlood = entMan.GetComponent<BloodstreamComponent>(woundedCultist);
            Assert.That(server.System<BloodstreamSystem>().TryModifyBleedAmount((woundedCultist, woundedBlood), 150f - woundedBlood.BleedAmount), Is.True);
            Assert.That(woundedBlood.BleedAmount, Is.EqualTo(150f));
            Assert.That(enchantSys.TryApplyEnchant(slab, "ClockworkEnchantSlabHeal", cultist), Is.True);
            var healUse = new AfterInteractEvent(cultist, slab, woundedCultist, entMan.GetComponent<TransformComponent>(woundedCultist).Coordinates, true);
            entMan.EventBus.RaiseLocalEvent(slab, healUse);
            Assert.That(healUse.Handled, Is.True);
            Assert.That(woundedBlood.BleedAmount, Is.Zero);
            Assert.That(damageSys.GetAllDamage(woundedCultist).GetTotal().Float(), Is.EqualTo(40f).Within(0.01f));
            Assert.That(entMan.HasComponent<ActiveItemEnchantComponent>(slab), Is.False);

            var borg = entMan.SpawnEntity("BorgChassisSelectable", coords.Offset(new Vector2(0f, 1f)));
            entMan.EnsureComponent<ClockworkCultistComponent>(borg);
            Assert.That(enchantSys.TryApplyEnchant(slab, "ClockworkEnchantSlabHeal", cultist), Is.True);
            var healBorg = new AfterInteractEvent(cultist, slab, borg, entMan.GetComponent<TransformComponent>(borg).Coordinates, true);
            entMan.EventBus.RaiseLocalEvent(slab, healBorg);
            Assert.That(healBorg.Handled, Is.False);
            Assert.That(entMan.HasComponent<ActiveItemEnchantComponent>(slab), Is.True);

            var deadCultist = entMan.SpawnEntity("MobHuman", coords.Offset(new Vector2(0f, 1f)));
            Assert.That(cultistSys.TryConvertCultist(deadCultist, giveConversionItem: false), Is.True);
            mobStateSys.ChangeMobState(deadCultist, MobState.Dead);
            var healDead = new AfterInteractEvent(cultist, slab, deadCultist, entMan.GetComponent<TransformComponent>(deadCultist).Coordinates, true);
            entMan.EventBus.RaiseLocalEvent(slab, healDead);
            Assert.That(healDead.Handled, Is.False);
            Assert.That(entMan.HasComponent<ActiveItemEnchantComponent>(slab), Is.True);

            // 4. SlabReform: мгновенное преобразование WallSolid и WallSolidRust в потайную стену WallClockFalse; усиленная стена отклоняется.
            var reinforcedWall = entMan.SpawnEntity("WallReinforced", coords.Offset(new Vector2(1f, -1f)));
            Assert.That(enchantSys.TryApplyEnchant(slab, "ClockworkEnchantSlabReform", cultist), Is.True);
            var reformReinforced = new AfterInteractEvent(cultist, slab, reinforcedWall, entMan.GetComponent<TransformComponent>(reinforcedWall).Coordinates, true);
            entMan.EventBus.RaiseLocalEvent(slab, reformReinforced);
            Assert.That(reformReinforced.Handled, Is.False);
            Assert.That(entMan.HasComponent<ActiveItemEnchantComponent>(slab), Is.True);

            wallToReform = solidWall;
            var reformSolid = new AfterInteractEvent(cultist, slab, wallToReform, entMan.GetComponent<TransformComponent>(wallToReform).Coordinates, true);
            entMan.EventBus.RaiseLocalEvent(slab, reformSolid);
            Assert.That(reformSolid.Handled, Is.True);
            Assert.That(entMan.Deleted(wallToReform) || entMan.IsQueuedForDeletion(wallToReform), Is.True);
            Assert.That(entMan.HasComponent<ActiveItemEnchantComponent>(slab), Is.False);

            // Проверяем, что WallSolidRust (имеет WallReplacementMarkerComponent) тоже мгновенно преобразуется в WallClockFalse.
            rustedWall = entMan.SpawnEntity("WallSolidRust", coords.Offset(new Vector2(-1f, -2f)));
            Assert.That(enchantSys.TryApplyEnchant(slab, "ClockworkEnchantSlabReform", cultist), Is.True);
            Assert.That(enchantSys.TrySlabReform((slab, entMan.GetComponent<ClockworkSlabComponent>(slab)), wallToReform, cultist), Is.False);
            Assert.That(entMan.HasComponent<ActiveItemEnchantComponent>(slab), Is.True);
            var reformRusted = new AfterInteractEvent(cultist, slab, rustedWall, entMan.GetComponent<TransformComponent>(rustedWall).Coordinates, true);
            entMan.EventBus.RaiseLocalEvent(slab, reformRusted);
            Assert.That(reformRusted.Handled, Is.True);
            Assert.That(entMan.Deleted(rustedWall) || entMan.IsQueuedForDeletion(rustedWall), Is.True);
            Assert.That(entMan.HasComponent<ActiveItemEnchantComponent>(slab), Is.False);

            EntityUid? foundFalseWall = null;
            var falseWallCount = 0;
            var metaQuery = entMan.EntityQueryEnumerator<MetaDataComponent>();
            while (metaQuery.MoveNext(out var uid, out var meta))
            {
                if (!entMan.IsQueuedForDeletion(uid) && meta.EntityPrototype?.ID == "SunriseWallSolidFalse")
                {
                    falseWallCount++;
                    foundFalseWall ??= uid;
                }
            }
            Assert.That(falseWallCount, Is.EqualTo(2));
            Assert.That(foundFalseWall, Is.Not.Null);
            sampleFalseWall = foundFalseWall!.Value;

            // Потайная стена SunriseWallSolidFalse: закрыта по умолчанию и игнорирует не-культистов, но открывается культистом.
            var falseDoor = entMan.GetComponent<DoorComponent>(sampleFalseWall);
            Assert.That(falseDoor.State, Is.EqualTo(DoorState.Closed));
            Assert.That(entMan.HasComponent<ClockworkFalseWallComponent>(sampleFalseWall), Is.True);
            Assert.That(doorSys.TryOpen(sampleFalseWall, falseDoor, user: victim), Is.False);
            Assert.That(falseDoor.State, Is.EqualTo(DoorState.Closed));
            Assert.That(doorSys.TryOpen(sampleFalseWall, falseDoor, user: cultist), Is.True);
        });

        await pair.RunSeconds(1.2f);

        await server.WaitAssertion(() =>
        {
            var falseDoor = entMan.GetComponent<DoorComponent>(sampleFalseWall);
            Assert.That(falseDoor.State, Is.EqualTo(DoorState.Open));

            var wallCoords = entMan.GetComponent<TransformComponent>(sampleFalseWall).Coordinates;

            // Если на тайле потайной стены стоит моб, закрытие должно блокироваться.
            var blockingMob = entMan.SpawnEntity("MobHuman", wallCoords);
            Assert.That(doorSys.TryClose(sampleFalseWall, falseDoor, user: cultist), Is.False);
            Assert.That(falseDoor.State, Is.EqualTo(DoorState.Open));
            entMan.DeleteEntity(blockingMob);

            // Спавним структуру на том же тайле, чтобы убедиться, что PerformCollisionCheck = false позволяет культисту закрыть стену поверх неё.
            blockingAltar = entMan.SpawnEntity(AltarProtoId, wallCoords);
            Assert.That(doorSys.TryClose(sampleFalseWall, falseDoor, user: cultist), Is.True);
        });

        await pair.RunSeconds(1.2f);

        await server.WaitAssertion(() =>
        {
            var falseDoor = entMan.GetComponent<DoorComponent>(sampleFalseWall);
            Assert.That(falseDoor.State, Is.EqualTo(DoorState.Closed));
            entMan.QueueDeleteEntity(blockingAltar);

            // 5. SlabHide + изоляция UiKey + клик предметом по структуре раскрывает её, а по самомаскированной Табличке — нет.
            altar = entMan.SpawnEntity(AltarProtoId, coords.Offset(new Vector2(-1f, -1f)));
            Assert.That(entMan.GetComponent<TransformComponent>(altar).Anchored, Is.True);
            beacon = entMan.SpawnEntity(BeaconProtoId, coords.Offset(new Vector2(-2f, 0f)));

            Assert.That(enchantSys.TryApplyEnchant(slab, "ClockworkEnchantSlabHide", cultist), Is.True);
            var hideInteract = new AfterInteractEvent(cultist, slab, altar, entMan.GetComponent<TransformComponent>(altar).Coordinates, true);
            entMan.EventBus.RaiseLocalEvent(slab, hideInteract);
            Assert.That(hideInteract.Handled, Is.True);

            // Чужой UiKey не должен применять маскировку.
            var wrongUiMsg = new RadialSelectorSelectedMessage($"{entMan.GetNetEntity(altar)}|TableBrass")
            {
                Actor = cultist,
                UiKey = RadialSelectorUiKey.Key,
            };
            entMan.EventBus.RaiseLocalEvent(slab, wrongUiMsg);
            Assert.That(disguiseSys.IsDisguised(altar), Is.False);
            Assert.That(entMan.HasComponent<ActiveItemEnchantComponent>(slab), Is.True);

            // Правильный UiKey применяет маскировку и списывает заряд.
            var rightUiMsg = new RadialSelectorSelectedMessage($"{entMan.GetNetEntity(altar)}|TableBrass")
            {
                Actor = cultist,
                UiKey = ClockworkMagicUiKey.Disguise,
            };
            entMan.EventBus.RaiseLocalEvent(slab, rightUiMsg);
            Assert.That(disguiseSys.IsDisguised(altar), Is.True);
            Assert.That(entMan.HasComponent<ActiveItemEnchantComponent>(slab), Is.False);

            // Посторонний предмет при клике на замаскированную структуру раскрывает её (RevealOnInteractUsing = true).
            var foreignItem = entMan.SpawnEntity("Crowbar", coords);
            var revealAltarByItem = new InteractUsingEvent(cultist, foreignItem, altar, entMan.GetComponent<TransformComponent>(altar).Coordinates);
            entMan.EventBus.RaiseLocalEvent(altar, revealAltarByItem);
            Assert.That(disguiseSys.IsDisguised(altar), Is.False);

            // Самомаскировка Таблички в плюшку: клик посторонним предметом не раскрывает её (RevealOnInteractUsing = false).
            Assert.That(enchantSys.TryApplyEnchant(slab, "ClockworkEnchantSlabHide", cultist), Is.True);
            var selfHideUse = new UseInHandEvent(cultist);
            entMan.EventBus.RaiseLocalEvent(slab, selfHideUse);
            Assert.That(selfHideUse.Handled, Is.True);
            Assert.That(disguiseSys.IsDisguised(slab), Is.True);
            Assert.That(entMan.HasComponent<ActiveItemEnchantComponent>(slab), Is.False);

            var interactDisguisedSlab = new InteractUsingEvent(cultist, foreignItem, slab, entMan.GetComponent<TransformComponent>(slab).Coordinates);
            entMan.EventBus.RaiseLocalEvent(slab, interactDisguisedSlab);
            Assert.That(disguiseSys.IsDisguised(slab), Is.True);

            // Раскрытие самомаскированной Таблички по UseInHand культиста работает как положено.
            var revealSlabUse = new UseInHandEvent(cultist);
            entMan.EventBus.RaiseLocalEvent(slab, revealSlabUse);
            Assert.That(revealSlabUse.Handled, Is.True);
            Assert.That(disguiseSys.IsDisguised(slab), Is.False);

            // 6. SlabTeleport: UseInHand предлагает Алтари (не Маяки); блинк за стену блокируется; блинк на 4 тайла работает.
            Assert.That(enchantSys.TryApplyEnchant(slab, "ClockworkEnchantSlabTeleport", cultist), Is.True);
            var openTeleportMenu = new UseInHandEvent(cultist);
            entMan.EventBus.RaiseLocalEvent(slab, openTeleportMenu);
            Assert.That(openTeleportMenu.Handled, Is.True);

            Assert.That(uiSys.TryGetUiState<RadialSelectorBuiState>(slab, ClockworkMagicUiKey.Teleport, out var tpState), Is.True);
            var altarIdStr = entMan.GetNetEntity(altar).ToString();
            var beaconIdStr = entMan.GetNetEntity(beacon).ToString();
            Assert.That(tpState!.PersonalEntries[entMan.GetNetEntity(cultist)].Any(e => e.Id == altarIdStr), Is.True);
            Assert.That(tpState.PersonalEntries[entMan.GetNetEntity(cultist)].Any(e => e.Id == beaconIdStr), Is.False);

            // Ставим стену для проверки LOS-блокировки в направлении (0, +2), цель (0, +4).
            entMan.SpawnEntity("WallSolid", coords.Offset(new Vector2(0f, 2f)));
            var blockedCoords = coords.Offset(new Vector2(0f, 4f));
            var blockedBlink = new AfterInteractEvent(cultist, slab, null, blockedCoords, canReach: false);
            entMan.EventBus.RaiseLocalEvent(slab, blockedBlink);
            Assert.That(blockedBlink.Handled, Is.False);
            Assert.That(entMan.HasComponent<ClockworkTeleportChannelingComponent>(cultist), Is.False);

            // Свободный блинк на (4, 0) с CanReach = false.
            blinkCoords = coords.Offset(new Vector2(4f, 0f));
            var openBlink = new AfterInteractEvent(cultist, slab, null, blinkCoords, canReach: false);
            entMan.EventBus.RaiseLocalEvent(slab, openBlink);
            Assert.That(openBlink.Handled, Is.True);
            Assert.That(entMan.HasComponent<ClockworkTeleportChannelingComponent>(cultist), Is.True);
        });

        await pair.RunSeconds(1.8f);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<ClockworkTeleportChannelingComponent>(cultist), Is.False);
            Assert.That(entMan.HasComponent<ActiveItemEnchantComponent>(slab), Is.False);

            var finalPos = xformSys.GetMapCoordinates(cultist).Position;
            var expectedPos = xformSys.ToMapCoordinates(blinkCoords).Position;
            Assert.That(Vector2.Distance(finalPos, expectedPos), Is.LessThan(0.25f));
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task TimeStopDomeFilterAndCleanupTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var cultistSys = server.System<ClockworkCultistSystem>();
        var enchantSys = server.System<ClockworkItemEnchantSystem>();
        var handsSys = server.System<SharedHandsSystem>();
        var damageSys = server.System<DamageableSystem>();
        var solutionSys = server.System<SharedSolutionContainerSystem>();
        var movementSpeedSys = server.System<MovementSpeedModifierSystem>();
        var actionBlockerSys = server.System<ActionBlockerSystem>();
        var physicsSys = server.System<SharedPhysicsSystem>();
        var mapSys = server.System<SharedMapSystem>();
        var xformSys = server.System<SharedTransformSystem>();
        var tileDefMan = server.ResolveDependency<ITileDefinitionManager>();

        var map = await pair.CreateTestMap();
        var coords = new EntityCoordinates(map.Grid, 0.5f, 0.5f);

        EntityUid nonCultist = default;
        EntityUid cultist = default;
        EntityUid wall = default;
        EntityUid dome = default;
        EntityUid shard = default;
        EntityUid projectile = default;
        EntityUid reconstructBorg = default;
        var savedProjVelocity = new Vector2(0f, -3f);
        float baseWalkSpeed = 0f;
        float baseSprintSpeed = 0f;
        float bruteBefore = 0f;
        float burnBefore = 0f;

        await server.WaitAssertion(() =>
        {
            ClockworkTestSetup.EnsureFloor(mapSys, tileDefMan, map.Grid, map.GridCoords, radius: 5);

            nonCultist = entMan.SpawnEntity("MobHuman", coords.Offset(new Vector2(1f, 0f)));
            cultist = entMan.SpawnEntity("SunriseClockworkHighBleedingTestHuman", coords.Offset(new Vector2(-1f, 0f)));
            Assert.That(cultistSys.TryConvertCultist(cultist, giveConversionItem: false), Is.True);

            wall = entMan.SpawnEntity("WallSolid", coords.Offset(new Vector2(0f, 1f)));

            // Настроение не должно менять контрольную скорость во время проверки купола.
            entMan.RemoveComponent<Content.Server._Sunrise.Mood.MoodComponent>(nonCultist);
            movementSpeedSys.RefreshMovementSpeedModifiers(nonCultist);
            var moveMod = entMan.GetComponent<MovementSpeedModifierComponent>(nonCultist);
            baseWalkSpeed = moveMod.WalkSpeedModifier;
            baseSprintSpeed = moveMod.SprintSpeedModifier;

            dome = entMan.SpawnEntity(DomeProtoId, coords);
            projectile = entMan.SpawnEntity("BulletPistol", coords.Offset(new Vector2(0f, -1f)));
            physicsSys.SetLinearVelocity(projectile, savedProjVelocity);
        });

        await pair.RunSeconds(0.25f);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<ClockworkTimeSlowedComponent>(nonCultist), Is.True);
            Assert.That(entMan.HasComponent<ClockworkTimeSlowedComponent>(cultist), Is.False);
            Assert.That(entMan.HasComponent<ClockworkTimeSlowedComponent>(wall), Is.False);
            Assert.That(entMan.HasComponent<ClockworkTimeSlowedComponent>(dome), Is.False);

            var moveMod = entMan.GetComponent<MovementSpeedModifierComponent>(nonCultist);
            Assert.That(moveMod.WalkSpeedModifier, Is.EqualTo(baseWalkSpeed * 0.15f).Within(0.02f));
            Assert.That(moveMod.SprintSpeedModifier, Is.EqualTo(baseSprintSpeed * 0.15f).Within(0.02f));
            Assert.That(actionBlockerSys.CanMove(nonCultist), Is.True);
            Assert.That(actionBlockerSys.CanMove(cultist), Is.True);

            // Снаряд внутри купола остаётся Dynamic, но сильно замедляется (~0.08x).
            Assert.That(entMan.HasComponent<ClockworkTimeFrozenProjectileComponent>(projectile), Is.True);
            var projPhys = entMan.GetComponent<PhysicsComponent>(projectile);
            Assert.That(projPhys.BodyType, Is.EqualTo(BodyType.Dynamic));
            Assert.That(projPhys.LinearVelocity.Length(), Is.GreaterThan(0.05f).And.LessThan(0.5f));

            // Повторный вызов FreezeEntity на уже замедленном снаряде не должен повторно делить его скорость.
            var domeSys = server.System<ClockworkTimeStopDomeSystem>();
            domeSys.FreezeEntity(projectile, projPhys, dome);
            var frozenComp = entMan.GetComponent<ClockworkTimeFrozenProjectileComponent>(projectile);
            Assert.That(frozenComp.OriginalBodyType, Is.EqualTo(BodyType.Dynamic));
            Assert.That(frozenComp.SavedLinearVelocity.Y, Is.LessThan(-1.5f));
            Assert.That(projPhys.LinearVelocity.Length(), Is.GreaterThan(0.05f).And.LessThan(0.5f));

            // Удаляем купол: снаряд должен мгновенно восстановить полную скорость.
            entMan.DeleteEntity(dome);

            Assert.That(entMan.HasComponent<ClockworkTimeFrozenProjectileComponent>(projectile), Is.False);
            Assert.That(projPhys.BodyType, Is.EqualTo(BodyType.Dynamic));
            Assert.That(projPhys.LinearVelocity.Y, Is.LessThan(-1.5f));
        });

        await pair.RunSeconds(0.6f);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<ClockworkTimeSlowedComponent>(nonCultist), Is.False);
            Assert.That(actionBlockerSys.CanMove(nonCultist), Is.True);
            var moveMod = entMan.GetComponent<MovementSpeedModifierComponent>(nonCultist);
            var restoredWalk = moveMod.WalkSpeedModifier;
            var restoredSprint = moveMod.SprintSpeedModifier;

            // Повторный ручной пересчёт подтверждает, что модификатор купола уже полностью снят в ComponentShutdown.
            movementSpeedSys.RefreshMovementSpeedModifiers(nonCultist);
            Assert.That(restoredWalk, Is.EqualTo(baseWalkSpeed).Within(0.001f));
            Assert.That(restoredSprint, Is.EqualTo(moveMod.SprintSpeedModifier).Within(0.001f));
            Assert.That(restoredSprint, Is.GreaterThan(baseSprintSpeed * 0.9f));

            // Проверяем чару Reconstruction на Осколке (отложенная волна 2с, лечение культистов, конверсия боргов и вероятностная конвертация полов).
            var wound = new DamageSpecifier();
            wound.DamageDict["Blunt"] = 45;
            wound.DamageDict["Heat"] = 45;
            damageSys.TryChangeDamage(cultist, wound, ignoreResistances: true, ignoreGlobalModifiers: true, ignoreVariance: true);
            var dmgBefore = damageSys.GetAllDamage(cultist).DamageDict;
            bruteBefore = dmgBefore["Blunt"].Float();
            burnBefore = dmgBefore["Heat"].Float();
            Assert.That(bruteBefore, Is.GreaterThanOrEqualTo(45f));
            Assert.That(burnBefore, Is.GreaterThanOrEqualTo(45f));

            reconstructBorg = entMan.SpawnEntity("BorgChassisSelectable", coords.Offset(new Vector2(2f, 0f)));
            Assert.That(entMan.HasComponent<ClockworkCultistComponent>(reconstructBorg), Is.False);

            shard = entMan.SpawnEntity(ShardProtoId, coords);
            Assert.That(handsSys.TryPickupAnyHand(cultist, shard), Is.True);
            Assert.That(enchantSys.TryApplyEnchant(shard, "ClockworkEnchantShardReconstruct", cultist), Is.True);

            var crushEv = new UseInHandEvent(cultist);
            entMan.EventBus.RaiseLocalEvent(shard, crushEv);
            Assert.That(crushEv.Handled, Is.True);
            Assert.That(entMan.Deleted(shard) || entMan.IsQueuedForDeletion(shard), Is.True);

            // Повторный вызов в том же тике не создаёт вторую волну.
            Assert.That(enchantSys.TryUseShardInHand((shard, entMan.GetComponent<ClockworkShardComponent>(shard)), cultist), Is.False);

            var otherDeadCultist = entMan.SpawnEntity("MobHuman", coords);
            Assert.That(cultistSys.TryConvertCultist(otherDeadCultist, giveConversionItem: false), Is.True);
            server.System<MobStateSystem>().ChangeMobState(otherDeadCultist, MobState.Dead);
            var otherMind = server.System<SharedMindSystem>().CreateMind(null, "Second target");
            server.System<SharedMindSystem>().TransferTo(otherMind, otherDeadCultist);
            Assert.That(enchantSys.TryReviveCultistAsGolem((shard, entMan.GetComponent<ClockworkShardComponent>(shard)), otherDeadCultist, cultist), Is.False);
            Assert.That(entMan.IsQueuedForDeletion(otherDeadCultist), Is.False);

            var reconstructBlood = entMan.GetComponent<BloodstreamComponent>(cultist);
            Assert.That(server.System<BloodstreamSystem>().TryModifyBleedAmount((cultist, reconstructBlood), 150f - reconstructBlood.BleedAmount), Is.True);
            Assert.That(reconstructBlood.BleedAmount, Is.EqualTo(150f));

            // Сразу после раздавливания эффект ещё не сработал: задержка волны составляет 2 секунды.
            var dmgImmediate = damageSys.GetAllDamage(cultist).DamageDict;
            Assert.That(dmgImmediate["Blunt"].Float(), Is.EqualTo(bruteBefore).Within(0.01f));
            Assert.That(dmgImmediate["Heat"].Float(), Is.EqualTo(burnBefore).Within(0.01f));
            Assert.That(entMan.HasComponent<ClockworkCultistComponent>(reconstructBorg), Is.False);

            var waveCount = 0;
            var waveQuery = entMan.EntityQueryEnumerator<ClockworkReconstructEffectComponent>();
            while (waveQuery.MoveNext(out _, out var wave))
            {
                waveCount++;
                Assert.That(wave.Triggered, Is.False);
            }
            Assert.That(waveCount, Is.EqualTo(1));
        });

        await pair.RunSeconds(2.3f);

        await server.WaitAssertion(() =>
        {
            // После 2 секунд волна срабатывает: культист вылечен на 40 Brute + 40 Burn и получил Epinephrine.
            var dmgAfter = damageSys.GetAllDamage(cultist).DamageDict;
            Assert.That(dmgAfter["Heat"].Float(), Is.LessThan(burnBefore - 30f));
            Assert.That(dmgAfter["Blunt"].Float(), Is.LessThan(bruteBefore - 30f));

            var blood = entMan.GetComponent<BloodstreamComponent>(cultist);
            Assert.That(blood.BleedAmount, Is.Zero);
            Assert.That(solutionSys.TryGetSolution(cultist, blood.BloodSolutionName, out _, out var bloodSolution), Is.True);
            Assert.That(bloodSolution!.GetTotalPrototypeQuantity("Epinephrine").Float(), Is.GreaterThan(0f));

            // Нейтральный киборг в радиусе волны обращён в культ.
            Assert.That(entMan.HasComponent<ClockworkCultistComponent>(reconstructBorg), Is.True);

            // Конвертация полов вероятностная (floorConversionChance: 0.2): часть тайлов в радиусе 4 стала FloorBrass, но не все.
            var cultistXform = entMan.GetComponent<TransformComponent>(cultist);
            var gridUid = xformSys.GetGrid(cultistXform.Coordinates);
            Assert.That(gridUid, Is.Not.Null);
            var grid = entMan.GetComponent<MapGridComponent>(gridUid!.Value);
            var centerTile = mapSys.CoordinatesToTile(gridUid.Value, grid, cultistXform.Coordinates);

            var totalTiles = 0;
            var brassTiles = 0;
            for (var dx = -4; dx <= 4; dx++)
            {
                for (var dy = -4; dy <= 4; dy++)
                {
                    if (dx * dx + dy * dy > 16)
                        continue;

                    var tileRef = mapSys.GetTileRef(gridUid.Value, grid, new Vector2i(centerTile.X + dx, centerTile.Y + dy));
                    if (tileRef.Tile.IsEmpty)
                        continue;

                    totalTiles++;
                    var tileDef = (ContentTileDefinition)tileDefMan[tileRef.Tile.TypeId];
                    if (tileDef.ID == "FloorBrass")
                        brassTiles++;
                }
            }

            Assert.That(totalTiles, Is.GreaterThan(20));
            Assert.That(brassTiles, Is.GreaterThan(0));
            Assert.That(brassTiles, Is.LessThan(totalTiles));
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// Проверяет, что чара «Реконструкция» на Странном осколке в радиусе 4 тайлов гарантированно обращает
    /// мышей и Иана в заводные формы (с переносом Mind и эффектом SunriseClockworkGearConvertEffect)
    /// и исцеляет уже существующего Клика без повторной перековки.
    /// </summary>
    [Test]
    public async Task ShardReconstructConvertsMouseAndIanWithMindTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var cultistSys = server.System<ClockworkCultistSystem>();
        var enchantSys = server.System<ClockworkItemEnchantSystem>();
        var handsSys = server.System<SharedHandsSystem>();
        var damageSys = server.System<DamageableSystem>();
        var mindSys = server.System<SharedMindSystem>();
        var mapSys = server.System<SharedMapSystem>();
        var tileDefMan = server.ResolveDependency<ITileDefinitionManager>();

        var map = await pair.CreateTestMap();
        var coords = new EntityCoordinates(map.Grid, 0.5f, 0.5f);

        EntityUid cultist = default;
        EntityUid shard = default;
        EntityUid mouse = default;
        EntityUid ian = default;
        EntityUid existingClik = default;
        EntityUid mouseMindId = default;
        EntityUid reconstructWave = default;

        await server.WaitPost(() =>
        {
            ClockworkTestSetup.EnsureFloor(mapSys, tileDefMan, map.Grid, map.GridCoords, radius: 5);

            cultist = entMan.SpawnEntity("MobHuman", coords);
            Assert.That(cultistSys.TryConvertCultist(cultist, giveConversionItem: false), Is.True);

            mouse = entMan.SpawnEntity("MobMouse", coords.Offset(new Vector2(2f, 0f)));
            ian = entMan.SpawnEntity("MobCorgiIan", coords.Offset(new Vector2(-2f, 0f)));
            existingClik = entMan.SpawnEntity("SunriseMobClockworkIan", coords.Offset(new Vector2(0f, 2f)));

            mouseMindId = mindSys.CreateMind(null, "ReconstructMouseMind");
            mindSys.TransferTo(mouseMindId, mouse, ghostCheckOverride: true);

            damageSys.TryChangeDamage(existingClik, new DamageSpecifier { DamageDict = { ["Blunt"] = 30 } }, true);

            // Этот сценарий проверяет реконструкцию в заданном радиусе, а не случайное блуждание NPC за две секунды зарядки.
            var npcs = server.System<NPCSystem>();
            npcs.SleepNPC(mouse);
            npcs.SleepNPC(ian);
            npcs.SleepNPC(existingClik);

            shard = entMan.SpawnEntity(ShardProtoId, coords);
            Assert.That(handsSys.TryPickupAnyHand(cultist, shard), Is.True);
            Assert.That(enchantSys.TryApplyEnchant(shard, "ClockworkEnchantShardReconstruct", cultist), Is.True);

            var crushEv = new UseInHandEvent(cultist);
            entMan.EventBus.RaiseLocalEvent(shard, crushEv);
            Assert.That(crushEv.Handled, Is.True);
            var waves = entMan.EntityQueryEnumerator<ClockworkReconstructEffectComponent>();
            while (waves.MoveNext(out var waveUid, out var wave))
            {
                if (wave.User == cultist)
                    reconstructWave = waveUid;
            }
            Assert.That(reconstructWave, Is.Not.EqualTo(default(EntityUid)));
        });

        await pair.RunSeconds(2.15f);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.GetComponent<ClockworkReconstructEffectComponent>(reconstructWave).Triggered, Is.True,
                "Проверяем завершение зарядки отдельно от результата обращения.");
            Assert.That(entMan.EntityExists(mouse), Is.False);
            Assert.That(entMan.EntityExists(ian), Is.False);
            Assert.That(entMan.EntityExists(existingClik), Is.True);
            Assert.That(damageSys.GetAllDamage(existingClik).GetTotal().Float(), Is.LessThan(30f));

            var mouseCount = 0;
            var clikCount = 0;
            var gearEffectCount = 0;
            var query = entMan.EntityQueryEnumerator<MetaDataComponent, TransformComponent>();
            while (query.MoveNext(out _, out var meta, out var xform))
            {
                if (xform.MapID != map.MapId)
                    continue;

                switch (meta.EntityPrototype?.ID)
                {
                    case "SunriseMobClockworkMouse":
                        mouseCount++;
                        break;
                    case "SunriseMobClockworkIan":
                        clikCount++;
                        break;
                    case "SunriseClockworkGearConvertEffect":
                        gearEffectCount++;
                        break;
                }
            }

            Assert.That(mouseCount, Is.EqualTo(1));
            Assert.That(clikCount, Is.EqualTo(2));
            Assert.That(gearEffectCount, Is.GreaterThanOrEqualTo(2));

            var mindComp = entMan.GetComponent<MindComponent>(mouseMindId);
            Assert.That(mindComp.OwnedEntity, Is.Not.Null);
            var ownedMouse = mindComp.OwnedEntity!.Value;
            Assert.That(entMan.EntityExists(ownedMouse), Is.True);
            Assert.That(entMan.GetComponent<MetaDataComponent>(ownedMouse).EntityPrototype?.ID, Is.EqualTo("SunriseMobClockworkMouse"));
            Assert.That(entMan.HasComponent<ClockworkAnimalComponent>(ownedMouse), Is.True);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task EquipmentDisguiseMagicSelectionAndRevivalTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var server = pair.Server;
        var client = pair.Client;
        var entMan = server.EntMan;
        var cultistSys = server.System<ClockworkCultistSystem>();
        var enchantSys = server.System<ClockworkItemEnchantSystem>();
        var handsSys = server.System<SharedHandsSystem>();
        var damageSys = server.System<DamageableSystem>();
        var mobStateSys = server.System<MobStateSystem>();
        var disguiseSys = server.System<DisguiseSystem>();
        var buckleSys = server.System<SharedBuckleSystem>();
        var ratvarLangSys = server.System<RatvarianLanguageSystem>();
        var toolSys = server.System<SharedToolSystem>();
        var uiSys = server.System<ServerUserInterfaceSystem>();
        var mapSys = server.System<SharedMapSystem>();
        var tileDefMan = server.ResolveDependency<ITileDefinitionManager>();

        var map = await pair.CreateTestMap();
        var coords = new EntityCoordinates(map.Grid, 0.5f, 0.5f);

        EntityUid cultist = default;
        EntityUid nonCultist = default;
        EntityUid altar = default;
        EntityUid slab = default;

        var originalAttachedEntity = await ClockworkTestSetup.Post(server, () => pair.Player!.AttachedEntity);
        try
        {
            await server.WaitPost(() =>
            {
                ClockworkTestSetup.EnsureFloor(mapSys, tileDefMan, map.Grid, map.GridCoords, radius: 5);
                cultist = entMan.SpawnEntity("MobHuman", coords);
                server.PlayerMan.SetAttachedEntity(pair.Player!, cultist);
            });
            await ClockworkTestSetup.AssertPost(server, () => cultistSys.TryConvertCultist(cultist, giveConversionItem: false), Is.True);
            await server.WaitPost(() =>
            {
                nonCultist = entMan.SpawnEntity("MobHuman", coords.Offset(new Vector2(1f, 0f)));
                slab = entMan.SpawnEntity(SlabProtoId, coords.Offset(new Vector2(1f, 0f)));
            });
            // 1. Защита фракционного снаряжения (кулдаун 2.5с от спама кликами).
            await ClockworkTestSetup.AssertPost(server, () => handsSys.TryPickupAnyHand(nonCultist, slab), Is.False);
            var dmgAfterFirst = await ClockworkTestSetup.Post(server, () => damageSys.GetAllDamage(nonCultist).GetTotal().Float());
            await ClockworkTestSetup.AssertPost(server, () => dmgAfterFirst, Is.GreaterThan(0f));
            var spamAttempt = await ClockworkTestSetup.Post(server, () => new GettingPickedUpAttemptEvent(nonCultist, slab, true));
            await server.WaitPost(() =>
            {
                entMan.EventBus.RaiseLocalEvent(slab, spamAttempt);
            });
            await ClockworkTestSetup.AssertPost(server, () => spamAttempt.Cancelled, Is.True);
            await ClockworkTestSetup.AssertPost(server, () => damageSys.GetAllDamage(nonCultist).GetTotal().Float(), Is.EqualTo(dmgAfterFirst).Within(0.01f));
            // 2. Язык Ратвара: транслитерация как латиницы, так и кириллицы.
            await ClockworkTestSetup.AssertPost(server, () => ratvarLangSys.Accentuate("Hello ratvar"), Is.Not.EqualTo("Hello ratvar"));
            var ruAccented = await ClockworkTestSetup.Post(server, () => ratvarLangSys.Accentuate("Привет ратвар"));
            await ClockworkTestSetup.AssertPost(server, () => ruAccented, Is.Not.EqualTo("Привет ратвар"));
            // 3. ActionPrepareClockworkMagic: прямой выбор для предмета в активной руке, KeepOpenOnSelect при пустой руке и запрет чар с пола.
            await ClockworkTestSetup.AssertPost(server, () => enchantSys.CanEnchant(slab, "ClockworkEnchantSlabStun", cultist, quiet: true), Is.False);
            var cultistComp = await ClockworkTestSetup.Post(server, () => entMan.GetComponent<ClockworkCultistComponent>(cultist));
            var actionUid = await ClockworkTestSetup.Post(server, () => cultistComp.PrepareMagicAction!.Value);
            await ClockworkTestSetup.AssertPost(server, () => enchantSys.TryPrepareMagic(cultist, actionUid), Is.True);
            var topMenuState = await ClockworkTestSetup.Post(server, () =>
            {
                uiSys.TryGetUiState<RadialSelectorBuiState>(actionUid, RadialSelectorUiKey.Key, out var result);
                return result;
            });
            await server.WaitAssertion(() => Assert.That(topMenuState, Is.Not.Null));
            await ClockworkTestSetup.AssertPost(server, () => topMenuState!.PersonalEntries[entMan.GetNetEntity(cultist)].Any(e => e.Id == "midas_touch"), Is.True);
            await ClockworkTestSetup.AssertPost(server, () => handsSys.TryPickupAnyHand(cultist, slab), Is.True);
            await ClockworkTestSetup.AssertPost(server, () => enchantSys.TryPrepareMagic(cultist, actionUid), Is.True);
            var slabMenuState = await ClockworkTestSetup.Post(server, () =>
            {
                uiSys.TryGetUiState<RadialSelectorBuiState>(slab, RadialSelectorUiKey.Key, out var result);
                return result;
            });
            await server.WaitAssertion(() => Assert.That(slabMenuState, Is.Not.Null));
            await ClockworkTestSetup.AssertPost(server, () => slabMenuState!.PersonalEntries[entMan.GetNetEntity(cultist)].All(e => e.Id.StartsWith("enchant|")), Is.True);
            // Переключаем активную руку на пустую -> в топе появляется плита с KeepOpenOnSelect = true.
            var handNames = await ClockworkTestSetup.Post(server, () => handsSys.EnumerateHands(cultist).ToList());
            if (await ClockworkTestSetup.Post(server, () => handNames.Count > 1))
            {
                var otherHand = await ClockworkTestSetup.Post(server, () => handNames.First(h => !handsSys.IsHolding(cultist, slab, out var holdingHand) || holdingHand != h));
                await server.WaitPost(() =>
                {
                    handsSys.TrySetActiveHand(cultist, otherHand);
                });
                await ClockworkTestSetup.AssertPost(server, () => enchantSys.TryPrepareMagic(cultist, actionUid), Is.True);
                var offhandState = await ClockworkTestSetup.Post(server, () =>
                {
                    uiSys.TryGetUiState<RadialSelectorBuiState>(actionUid, RadialSelectorUiKey.Key, out var result);
                    return result;
                });
                await server.WaitAssertion(() => Assert.That(offhandState, Is.Not.Null));
                var slabNetId = await ClockworkTestSetup.Post(server, () => $"item|{entMan.GetNetEntity(slab)}");
                await ClockworkTestSetup.AssertPost(server, () => offhandState!.PersonalEntries[entMan.GetNetEntity(cultist)].Any(e => e.Id == slabNetId && e.KeepOpenOnSelect), Is.True);
            }
            // 4. Маскировка TableWood (IconSmooth) + блок пристёгивания + локализация раскрытия + плюшка-плитка без раскрытия не-культистом.
            await server.WaitPost(() =>
            {
                altar = entMan.SpawnEntity(AltarProtoId, coords.Offset(new Vector2(-1f, 0f)));
            });
            await ClockworkTestSetup.AssertPost(server, () => disguiseSys.TryDisguise(altar, "TableWood"), Is.True);
            await ClockworkTestSetup.AssertPost(server, () => buckleSys.TryBuckle(cultist, cultist, altar, popup: false), Is.False);
            await ClockworkTestSetup.AssertPost(server, () => Loc.GetString("disguise-revealed", ("entity", altar)), Is.Not.EqualTo("disguise-revealed"));
            await ClockworkTestSetup.AssertPost(server, () => disguiseSys.TryDisguise(slab, "PlushieLizard"), Is.True);
            var nonCultistUsePlushie = await ClockworkTestSetup.Post(server, () => new UseInHandEvent(nonCultist));
            await server.WaitPost(() =>
            {
                entMan.EventBus.RaiseLocalEvent(slab, nonCultistUsePlushie);
            });
            await ClockworkTestSetup.AssertPost(server, () => nonCultistUsePlushie.Handled, Is.True);
            await ClockworkTestSetup.AssertPost(server, () => disguiseSys.IsDisguised(slab), Is.True);
            await ClockworkTestSetup.AssertPost(server, () => disguiseSys.TryRevealDisguise(slab, user: cultist), Is.True);
            await ClockworkTestSetup.AssertPost(server, () => disguiseSys.IsDisguised(slab), Is.False);
            // 5. Голем получает урон (Silicon/Metallic) и лечится SlabHeal; Осколок (Slicing + Melee 5) воскрешает мёртвого культиста через InteractUsingEvent.
            var golem = await ClockworkTestSetup.Post(server, () => entMan.SpawnEntity("SunriseMobClockworkGolem", coords.Offset(new Vector2(0f, -1f))));
            await ClockworkTestSetup.AssertPost(server, () => entMan.HasComponent<DamageableComponent>(golem), Is.True);
            var golemHit = await ClockworkTestSetup.Post(server, () => new DamageSpecifier { DamageDict = { ["Blunt"] = 60 } });
            await server.WaitPost(() =>
            {
                damageSys.TryChangeDamage(golem, golemHit, origin: nonCultist);
            });
            var golemDamaged = await ClockworkTestSetup.Post(server, () => damageSys.GetAllDamage(golem).GetTotal().Float());
            await ClockworkTestSetup.AssertPost(server, () => golemDamaged, Is.GreaterThan(0f));
            await ClockworkTestSetup.AssertPost(server, () => enchantSys.TryApplyEnchant(slab, "ClockworkEnchantSlabHeal", cultist), Is.True);
            var healGolem = await ClockworkTestSetup.Post(server, () => new AfterInteractEvent(cultist, slab, golem, entMan.GetComponent<TransformComponent>(golem).Coordinates, true));
            await server.WaitPost(() =>
            {
                entMan.EventBus.RaiseLocalEvent(slab, healGolem);
            });
            await ClockworkTestSetup.AssertPost(server, () => healGolem.Handled, Is.True);
            await ClockworkTestSetup.AssertPost(server, () => damageSys.GetAllDamage(golem).GetTotal().Float(), Is.LessThan(golemDamaged));
            var shard = await ClockworkTestSetup.Post(server, () => entMan.SpawnEntity(ShardProtoId, coords.Offset(new Vector2(0f, 1f))));
            await ClockworkTestSetup.AssertPost(server, () => toolSys.HasQuality(shard, SlicingQuality), Is.True);
            var shardMelee = await ClockworkTestSetup.Post(server, () =>
            {
                entMan.TryGetComponent<MeleeWeaponComponent>(shard, out var result);
                return result;
            });
            await server.WaitAssertion(() => Assert.That(shardMelee, Is.Not.Null));
            await ClockworkTestSetup.AssertPost(server, () => shardMelee!.Damage.DamageDict["Slash"].Float(), Is.EqualTo(5f).Within(0.01f));
            var deadCultist = await ClockworkTestSetup.Post(server, () => entMan.SpawnEntity("MobHuman", coords.Offset(new Vector2(0f, 1f))));
            await server.WaitPost(() => entMan.EnsureComponent<ActiveItemEnchantComponent>(shard).EnchantId = "ClockworkEnchantShardReconstruct");
            await ClockworkTestSetup.AssertPost(server, () => cultistSys.TryConvertCultist(deadCultist, giveConversionItem: false), Is.True);
            var heldCrowbar = await ClockworkTestSetup.Post(server, () => entMan.SpawnEntity("Crowbar", coords.Offset(new Vector2(0f, 1f))));
            await ClockworkTestSetup.AssertPost(server, () => handsSys.TryPickupAnyHand(deadCultist, heldCrowbar), Is.True);
            await server.WaitPost(() =>
            {
                mobStateSys.ChangeMobState(deadCultist, MobState.Dead);
            });
            // Труп без Mind не должен воскрешаться в безмозглого Голема и тратить осколок.
            var noMindReviveEv = await ClockworkTestSetup.Post(server, () => new InteractUsingEvent(cultist, shard, deadCultist, entMan.GetComponent<TransformComponent>(deadCultist).Coordinates));
            await server.WaitPost(() =>
            {
                entMan.EventBus.RaiseLocalEvent(deadCultist, noMindReviveEv);
            });
            await ClockworkTestSetup.AssertPost(server, () => noMindReviveEv.Handled, Is.False);
            await ClockworkTestSetup.AssertPost(server, () => entMan.IsQueuedForDeletion(shard), Is.False);
            await ClockworkTestSetup.AssertPost(server, () => entMan.IsQueuedForDeletion(deadCultist), Is.False);
            // Добавляем Mind трупу культиста: воскрешение проходит, а предмет из рук трупа сбрасывается на пол и не удаляется вместе с телом.
            var mindSys = await ClockworkTestSetup.Post(server, () => server.System<SharedMindSystem>());
            var deadMind = await ClockworkTestSetup.Post(server, () => mindSys.CreateMind(null, "DeadCultist"));
            await server.WaitPost(() =>
            {
                mindSys.TransferTo(deadMind, deadCultist);
            });
            var reviveEv = await ClockworkTestSetup.Post(server, () => new InteractUsingEvent(cultist, shard, deadCultist, entMan.GetComponent<TransformComponent>(deadCultist).Coordinates));
            await server.WaitPost(() =>
            {
                entMan.EventBus.RaiseLocalEvent(deadCultist, reviveEv);
            });
            await ClockworkTestSetup.AssertPost(server, () => reviveEv.Handled, Is.True);
            await ClockworkTestSetup.AssertPost(server, () => entMan.IsQueuedForDeletion(shard), Is.True);
            await ClockworkTestSetup.AssertPost(server, () => entMan.IsQueuedForDeletion(deadCultist), Is.True);
            await ClockworkTestSetup.AssertPost(server, () => enchantSys.TryReviveCultistAsGolem((shard, entMan.GetComponent<ClockworkShardComponent>(shard)), deadCultist, cultist), Is.False);
            await ClockworkTestSetup.AssertPost(server, () => entMan.Deleted(heldCrowbar) || entMan.IsQueuedForDeletion(heldCrowbar), Is.False);
            await ClockworkTestSetup.AssertPost(server, () => entMan.GetComponent<TransformComponent>(heldCrowbar).ParentUid, Is.Not.EqualTo(deadCultist));

            await pair.RunTicksSync(5);

            // На клиенте TableWood-маскировка Алтаря должна отображать видимый слой маскировки.
            await client.WaitAssertion(() =>
            {
                var cAltar = client.EntMan.GetEntity(entMan.GetNetEntity(altar));
                Assert.That(client.EntMan.TryGetComponent<SpriteComponent>(cAltar, out var cSprite), Is.True);
                var spriteSys = client.System<SpriteSystem>();
                Assert.That(spriteSys.LayerMapTryGet((cAltar, cSprite!), DisguiseVisualLayers.Disguise, out var disguiseIdx, false), Is.True);
                Assert.That(cSprite![disguiseIdx].Visible, Is.True);
            });

        }
        finally
        {
            await server.WaitPost(() => server.PlayerMan.SetAttachedEntity(pair.Player!,
                originalAttachedEntity is { } original && entMan.EntityExists(original) ? original : null));
        }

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
