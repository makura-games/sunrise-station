using System;
using System.Linq;
using System.Numerics;
using Content.Client.Popups;
using Content.Server._Sunrise.ClockworkCult;
using Content.Server._Sunrise.ClockworkCult.Mobs;
using Content.Server._Sunrise.ClockworkCult.Structures;
using Content.Server.Ghost.Roles;
using Content.Server.Ghost.Roles.Components;
using Content.Server.Gravity;
using Content.Server.Station.Systems;
using Content.Shared._Sunrise.ClockworkCult;
using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared._Sunrise.ClockworkCult.ItemEnchant;
using Content.Shared._Sunrise.Disguise;
using Content.Shared._Sunrise.ItemEnchant;
using Content.Shared._Sunrise.RadialConstruction;
using Content.Shared._Sunrise.Weapons.Ranged;
using Content.Shared.ActionBlocker;
using Content.Shared.Actions.Components;
using Content.Shared.Alert;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.Emp;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Interaction.Components;
using Content.Shared.Inventory;
using Content.Shared.Item.ItemToggle.Components;
using Content.Shared.Mind;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Systems;
using Content.Shared.Silicons.Borgs.Components;
using Content.Shared.Stacks;
using Content.Shared.Station.Components;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Systems;
using Robust.Client.GameObjects;
using Robust.Client.Input;
using Robust.Server.Player;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Input;
using Robust.Shared.Localization;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests._Sunrise.ClockworkCult;

[TestFixture]
public sealed class ClockworkCogscarabAndGolemTest
{
    [TestCase("SunriseMobCogscarab")]
    [TestCase("SunriseMobClockworkGolem")]
    public async Task ConstructsSpawnWithNightVision(string prototype)
    {
        await using var pair = await PoolManager.GetServerClient();
        var map = await pair.CreateTestMap();

        await pair.Server.WaitAssertion(() =>
        {
            var em = pair.Server.EntMan;
            var mob = em.SpawnEntity(prototype, map.GridCoords);
            var vision = em.GetComponent<Content.Shared.Overlays.NightVisionComponent>(mob);
            Assert.That(vision.Enabled, Is.True);
            Assert.That(vision.RelayOverlay, Is.False);
        });

        await pair.CleanReturnAsync();
    }

    private static readonly ProtoId<AlertPrototype> WindUpAlertId = "SunriseCogscarabWindUp";

    private static void AddStationArea(IEntityManager em, EntityUid grid)
    {
        var station = em.SpawnEntity(null, new EntityCoordinates(grid, 0, 0));
        em.AddComponent<StationDataComponent>(station);
        em.System<StationSystem>().AddGridToStation(station, grid);
    }

    /// <summary>
    /// Проверяет жизненный цикл когскараба: разрядка/урон при 0с, подзавод у маяка (гаечный ключ не заряжает),
    /// скрытие, запрет строить фабрикатор, подбор культистом с сохранением пилота/модулей и активация оболочки из руки.
    /// </summary>
    [Test]
    public async Task CogscarabLifecyclePickupAndShellActivationTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var server = pair.Server;
        var em = server.EntMan;
        var cultistSys = server.System<ClockworkCultistSystem>();
        var damageSys = server.System<DamageableSystem>();
        var mindSys = server.System<SharedMindSystem>();
        var alertsSys = server.System<AlertsSystem>();
        var hands = server.System<SharedHandsSystem>();
        var interaction = server.System<SharedInteractionSystem>();
        var ghostRoleSys = server.System<GhostRoleSystem>();
        var containerSys = server.System<SharedContainerSystem>();
        var playerMan = server.ResolveDependency<IPlayerManager>();
        var map = await pair.CreateTestMap();
        var coords = map.GridCoords;

        EntityUid scarab = default, cultist = default, mind = default, fabricator = default;
        EntityUid[] modules = [];

        await server.WaitAssertion(() =>
        {
            AddStationArea(em, map.Grid);
            cultist = em.SpawnEntity("MobHuman", coords);
            Assert.That(cultistSys.TryConvertCultist(cultist, giveConversionItem: false), Is.True);
            var nonCultist = em.SpawnEntity("MobHuman", coords);

            // Активация оболочки из руки культиста выгружает когскараба на сетку.
            var handShell = em.SpawnEntity("SunriseCogscarabShell", coords);
            Assert.That(hands.TryPickupAnyHand(cultist, handShell), Is.True);
            Assert.That(interaction.UseInHandInteraction(cultist, handShell, checkCanInteract: false), Is.True);
            var ghostRole = em.GetComponent<GhostRoleComponent>(handShell);
            var playerSession = playerMan.Sessions.First();
            Assert.That(ghostRoleSys.Takeover(playerSession, ghostRole.Identifier), Is.True);
            mind = mindSys.GetMind(playerSession.UserId)!.Value;
            scarab = em.GetComponent<MindComponent>(mind).OwnedEntity!.Value;
            Assert.That(em.GetComponent<MetaDataComponent>(scarab).EntityPrototype?.ID, Is.EqualTo("SunriseMobCogscarab"));
            Assert.That(containerSys.IsEntityInContainer(scarab), Is.False);
            Assert.That(em.GetComponent<TransformComponent>(scarab).ParentUid, Is.EqualTo(map.Grid.Owner));

            var chassis = em.GetComponent<BorgChassisComponent>(scarab);
            Assert.That(chassis.Active, Is.True);
            Assert.That(chassis.ModuleContainer.ContainedEntities.Count, Is.EqualTo(3));
            modules = chassis.ModuleContainer.ContainedEntities.ToArray();
            Assert.That(em.GetComponent<ClockworkCultistComponent>(scarab).PrepareMagicAction, Is.Null);

            // Иммунитет к EMP.
            em.AddComponent<Content.Shared.Power.Components.BatteryComponent>(scarab);
            Assert.That(server.System<Content.Server.Emp.EmpSystem>().TryEmpEffects(scarab, 100, TimeSpan.FromSeconds(2)), Is.False);

            // Скрытие и запрет строительства фабрикатора.
            var scarabSys = server.System<CogscarabSystem>();
            Assert.That(scarabSys.TryToggleHide((scarab, null)), Is.True);
            Assert.That(em.GetComponent<CogscarabComponent>(scarab).Hidden, Is.True);
            Assert.That(scarabSys.TryToggleHide((scarab, null)), Is.True);
            Assert.That(em.GetComponent<CogscarabComponent>(scarab).Hidden, Is.False);
            Assert.That(server.System<RadialConstructionSystem>().CanConstructByConstructionId(scarab, "SunriseCogscarabFabricator", quiet: true), Is.False);

            // Подбор только культистом (берём чистым культистом-помощником со свободными руками).
            var carrierCultist = em.SpawnEntity("MobHuman", coords);
            Assert.That(cultistSys.TryConvertCultist(carrierCultist, giveConversionItem: false), Is.True);
            Assert.That(server.System<ActionBlockerSystem>().CanPickup(nonCultist, scarab), Is.False);
            Assert.That(hands.TryPickupAnyHand(nonCultist, scarab, checkActionBlocker: false), Is.False);
            interaction.InteractHand(carrierCultist, scarab);
            Assert.That(hands.IsHolding(carrierCultist, scarab), Is.True);
            cultist = carrierCultist;

            // Гаечный ключ не заряжает когскараба.
            var wrench = em.SpawnEntity("Wrench", coords);
            Assert.That(hands.TryPickupAnyHand(cultist, wrench), Is.True);
            em.GetComponent<CogscarabComponent>(scarab).WindUpSeconds = 100f;
            interaction.InteractUsing(cultist, wrench, scarab, coords, checkCanInteract: false);
            Assert.That(em.GetComponent<CogscarabComponent>(scarab).WindUpSeconds, Is.LessThanOrEqualTo(100f));
        });

        await pair.RunTicksSync(5);
        await server.WaitAssertion(() =>
        {
            Assert.That(pair.Player!.AttachedEntity, Is.EqualTo(scarab));
            var chassis = em.GetComponent<BorgChassisComponent>(scarab);
            Assert.That(chassis.Active, Is.True);
            Assert.That(chassis.ModuleContainer.ContainedEntities, Is.EqualTo(modules));
            Assert.That(hands.TryDrop(cultist, scarab), Is.True);

            // При 0 с наносится урон и алерт становится максимальным.
            var scarabComp = em.GetComponent<CogscarabComponent>(scarab);
            scarabComp.WindUpSeconds = 0f;
            em.Dirty(scarab, scarabComp);
        });

        await pair.RunSeconds(2.2f);
        await server.WaitAssertion(() =>
        {
            var alertKey = server.ProtoMan.Index(WindUpAlertId).AlertKey;
            Assert.That(alertsSys.TryGetAlertState(scarab, alertKey, out var alertEmpty), Is.True);
            Assert.That(alertEmpty.Severity, Is.EqualTo(6));
            Assert.That(damageSys.GetPositiveDamage((scarab, em.GetComponent<DamageableComponent>(scarab))).GetTotal().Float(), Is.GreaterThanOrEqualTo(2f));

            // У маяка подзарядка восстанавливается; при гибели освобождается слот фабрикатора.
            var beacon = em.SpawnEntity("SunriseHeraldsBeacon", coords);
            var bx = em.GetComponent<TransformComponent>(beacon);
            if (!bx.Anchored)
                server.System<SharedTransformSystem>().AnchorEntity(beacon, bx);

            fabricator = em.SpawnEntity("SunriseCogscarabFabricator", coords.Offset(new Vector2(2, 0)));
            var fabComp = em.GetComponent<CogscarabFabricatorComponent>(fabricator);
            em.GetComponent<CogscarabComponent>(scarab).Fabricator = fabricator;
            fabComp.ProducedEntities.Add(scarab);
        });

        await pair.RunSeconds(2.2f);
        await server.WaitAssertion(() =>
        {
            Assert.That(em.GetComponent<CogscarabComponent>(scarab).WindUpSeconds, Is.GreaterThanOrEqualTo(10f));
            damageSys.TryChangeDamage(scarab, new DamageSpecifier { DamageDict = { ["Blunt"] = 50 } }, ignoreResistances: true);
        });

        await pair.RunTicksSync(2);
        await server.WaitAssertion(() =>
        {
            Assert.That(em.Deleted(scarab), Is.True);
            Assert.That(em.GetComponent<CogscarabFabricatorComponent>(fabricator).ProducedEntities.Contains(scarab), Is.False);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// Проверяет учёт слотов фабрикатора когскарабов: восстановление при doMapInit=false, заморозка при заполнении, активация оболочки и перезапуск при смерти.
    /// </summary>
    [Test]
    public async Task CogscarabFabricatorSlotTrackingTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var timing = server.ResolveDependency<IGameTiming>();
        var fabricators = server.System<CogscarabFabricatorSystem>();
        var map = await pair.CreateTestMap();

        EntityUid fabricator = default, scarab = default, shell = default;
        TimeSpan reconciledAt = default;

        // 1. Инициализация без MapInit очищает мёртвые/удалённые слоты и восстанавливает обратные ссылки.
        await server.WaitPost(() =>
        {
            fabricator = em.CreateEntityUninitialized("SunriseCogscarabFabricator", map.GridCoords);
            scarab = em.SpawnEntity("SunriseMobCogscarab", map.GridCoords);
            shell = em.SpawnEntity("SunriseCogscarabShell", map.GridCoords);
            var stale = em.SpawnEntity(null, map.GridCoords);
            em.DeleteEntity(stale);
            var dead = em.SpawnEntity("SunriseMobCogscarab", map.GridCoords);
            server.System<DamageableSystem>().TryChangeDamage(dead, new DamageSpecifier { DamageDict = { ["Blunt"] = 50 } }, ignoreResistances: true);

            var comp = em.GetComponent<CogscarabFabricatorComponent>(fabricator);
            comp.MaxActiveDrones = 4;
            comp.ProducedEntities.AddRange([scarab, shell, stale, dead]);
            comp.NextProduction = timing.CurTime;
            reconciledAt = timing.CurTime;
            em.InitializeAndStartEntity(fabricator, doMapInit: false);
        });

        await server.WaitAssertion(() =>
        {
            var comp = em.GetComponent<CogscarabFabricatorComponent>(fabricator);
            Assert.That(comp.ProducedEntities, Is.EquivalentTo(new[] { scarab, shell }));
            Assert.That(em.GetComponent<CogscarabComponent>(scarab).Fabricator, Is.EqualTo(fabricator));
            Assert.That(em.GetComponent<CogscarabShellComponent>(shell).Fabricator, Is.EqualTo(fabricator));
            Assert.That(comp.NextProduction, Is.EqualTo(reconciledAt + TimeSpan.FromSeconds(comp.ProductionInterval)));
        });

        await pair.RunTicksSync(2);
        await server.WaitPost(() =>
        {
            fabricators.ReconcileProducedEntities(fabricator);
            em.DeleteEntity(shell);
            server.System<DamageableSystem>().TryChangeDamage(scarab, new DamageSpecifier { DamageDict = { ["Blunt"] = 50 } }, ignoreResistances: true);
        });
        await pair.RunTicksSync(2);

        // 2. Полный фабрикатор замораживает NextProduction до освобождения слота, а активация оболочки сохраняет слот.
        TimeSpan fullDeadline = default, releasedDeadline = default;
        EntityUid activeScarab = default;
        await server.WaitPost(() =>
        {
            var comp = em.GetComponent<CogscarabFabricatorComponent>(fabricator);
            Assert.That(comp.ProducedEntities, Is.Empty);
            comp.MaxActiveDrones = 1;
            fullDeadline = comp.NextProduction = timing.CurTime;
            var fullShell = em.SpawnEntity("SunriseCogscarabShell", map.GridCoords);
            em.GetComponent<CogscarabShellComponent>(fullShell).Fabricator = fabricator;
            comp.ProducedEntities.Add(fullShell);
            shell = fullShell;
        });

        await pair.RunTicksSync(3);
        await server.WaitAssertion(() =>
            Assert.That(em.GetComponent<CogscarabFabricatorComponent>(fabricator).NextProduction, Is.EqualTo(fullDeadline)));

        await server.WaitPost(() =>
        {
            em.DeleteEntity(shell);
            var comp = em.GetComponent<CogscarabFabricatorComponent>(fabricator);
            releasedDeadline = comp.NextProduction;

            var newShell = em.SpawnEntity("SunriseCogscarabShell", map.GridCoords);
            em.GetComponent<CogscarabShellComponent>(newShell).Fabricator = fabricator;
            comp.ProducedEntities.Add(newShell);
            var minds = server.System<SharedMindSystem>();
            var (mindUid, _) = minds.CreateMind(null, "Fabricator test");
            minds.TransferTo(mindUid, newShell, ghostCheckOverride: true);
            activeScarab = comp.ProducedEntities.Single();
        });

        await pair.RunTicksSync(2);
        await server.WaitAssertion(() =>
        {
            var comp = em.GetComponent<CogscarabFabricatorComponent>(fabricator);
            Assert.That(em.HasComponent<CogscarabComponent>(activeScarab), Is.True);
            Assert.That(comp.ProducedEntities, Is.EquivalentTo(new[] { activeScarab }));
            Assert.That(comp.NextProduction, Is.EqualTo(releasedDeadline));
        });

        TimeSpan deathAt = default;
        await server.WaitPost(() =>
        {
            deathAt = timing.CurTime;
            server.System<DamageableSystem>().TryChangeDamage(activeScarab, new DamageSpecifier { DamageDict = { ["Blunt"] = 50 } }, ignoreResistances: true);
        });
        await pair.RunTicksSync(2);
        await server.WaitAssertion(() =>
        {
            var comp = em.GetComponent<CogscarabFabricatorComponent>(fabricator);
            Assert.That(comp.ProducedEntities, Is.Empty);
            Assert.That(comp.NextProduction, Is.EqualTo(deathAt + TimeSpan.FromSeconds(comp.ProductionInterval)));
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// Проверяет навигацию когскараба к маякам: ручное/авто включение, переключение при потере маяка, игнор других карт и приватность PVS владельцу.
    /// </summary>
    [Test]
    public async Task CogscarabRechargeGuidanceTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var server = pair.Server;
        var em = server.EntMan;
        var scarabSys = server.System<CogscarabSystem>();
        var xformSys = server.System<SharedTransformSystem>();
        var timing = server.ResolveDependency<IGameTiming>();
        var map = await pair.CreateTestMap();
        var otherMap = await pair.CreateTestMap();
        var origin = map.GridCoords;

        EntityUid first = default, second = default, third = default, fourth = default, scarab = default, witness = default;

        await server.WaitPost(() =>
        {
            var maps = server.System<SharedMapSystem>();
            var tiles = server.ResolveDependency<ITileDefinitionManager>();
            ClockworkTestSetup.EnsureFloor(maps, tiles, map.Grid, origin, 20);
            ClockworkTestSetup.EnsureFloor(maps, tiles, otherMap.Grid, otherMap.GridCoords, 2);
            AddStationArea(em, map.Grid);
            AddStationArea(em, otherMap.Grid);
            first = em.SpawnEntity("SunriseHeraldsBeacon", origin.Offset(new Vector2(6, 0)));
            second = em.SpawnEntity("SunriseHeraldsBeacon", origin.Offset(new Vector2(10, 0)));
            third = em.SpawnEntity("SunriseHeraldsBeacon", origin.Offset(new Vector2(14, 0)));
            fourth = em.SpawnEntity("SunriseHeraldsBeacon", origin.Offset(new Vector2(18, 0)));
            em.SpawnEntity("SunriseHeraldsBeacon", otherMap.GridCoords);

            scarab = em.SpawnEntity("SunriseMobCogscarab", origin);
            witness = em.SpawnEntity("SunriseMobCogscarab", origin.Offset(new Vector2(1, 0)));
            server.PlayerMan.SetAttachedEntity(pair.Player!, scarab);

            // Приватность PVS: у владельца и свидетеля включена навигация, но клиент видит компонент только у владельца.
            Assert.That(scarabSys.TryToggleRechargeGuidance((scarab, null)), Is.True);
            Assert.That(scarabSys.TryStartRechargeGuidance((witness, null)), Is.True);
        });

        await pair.RunTicksSync(10);
        await pair.Client.WaitAssertion(() =>
        {
            var cEm = pair.Client.EntMan;
            Assert.That(cEm.GetComponent<CogscarabRechargeGuidanceComponent>(cEm.GetEntity(em.GetNetEntity(scarab))).State,
                Is.EqualTo(CogscarabGuidanceState.Tracking));
            Assert.That(cEm.HasComponent<CogscarabRechargeGuidanceComponent>(cEm.GetEntity(em.GetNetEntity(witness))), Is.False);
        });

        // Потеря маяка (удаление, открепление, маскировка) переключает на следующий маяк.
        await server.WaitPost(() => em.DeleteEntity(first));
        await pair.RunSeconds(0.25f);
        await server.WaitAssertion(() =>
            Assert.That(em.GetComponent<CogscarabRechargeGuidanceComponent>(scarab).Beacon, Is.EqualTo(second)));

        await server.WaitPost(() => xformSys.Unanchor(second, em.GetComponent<TransformComponent>(second)));
        await pair.RunSeconds(0.25f);
        await server.WaitAssertion(() =>
            Assert.That(em.GetComponent<CogscarabRechargeGuidanceComponent>(scarab).Beacon, Is.EqualTo(third)));

        await server.WaitPost(() =>
        {
            var disguisable = em.EnsureComponent<DisguisableComponent>(third);
            disguisable.DisguisePrototypes.Add("TableBrass");
            server.System<DisguiseSystem>().TryDisguise((third, disguisable), "TableBrass");
        });
        await pair.RunSeconds(0.25f);
        await server.WaitAssertion(() =>
            Assert.That(em.GetComponent<CogscarabRechargeGuidanceComponent>(scarab).Beacon, Is.EqualTo(fourth)));

        // Игнор маяков с других карт при отсутствии локальных и авто-подхват нового локального.
        await server.WaitPost(() => xformSys.Unanchor(fourth, em.GetComponent<TransformComponent>(fourth)));
        await pair.RunSeconds(0.25f);
        await server.WaitAssertion(() =>
        {
            var guidance = em.GetComponent<CogscarabRechargeGuidanceComponent>(scarab);
            Assert.That(guidance.Beacon, Is.Null);
            Assert.That(guidance.State, Is.EqualTo(CogscarabGuidanceState.Unavailable));
            xformSys.AnchorEntity((fourth, em.GetComponent<TransformComponent>(fourth)));
        });

        await pair.RunSeconds(0.25f);
        await server.WaitAssertion(() =>
            Assert.That(em.GetComponent<CogscarabRechargeGuidanceComponent>(scarab).Beacon, Is.EqualTo(fourth)));

        // Приближение к маяку переводит в InsideZone, заряжает и сбрасывает LowWindUpWarned.
        await server.WaitPost(() =>
        {
            var comp = em.GetComponent<CogscarabComponent>(scarab);
            comp.BeaconRange = 2;
            comp.WindUpSeconds = 76;
            comp.LowWindUpWarned = true;
            xformSys.SetCoordinates(scarab, em.GetComponent<TransformComponent>(fourth).Coordinates.Offset(new Vector2(0, 1)));
        });

        await pair.RunSeconds(2.5f);
        await server.WaitAssertion(() =>
        {
            var comp = em.GetComponent<CogscarabComponent>(scarab);
            Assert.That(em.GetComponent<CogscarabRechargeGuidanceComponent>(scarab).State, Is.EqualTo(CogscarabGuidanceState.InsideZone));
            Assert.That(comp.WindUpSeconds, Is.GreaterThan(76f));
            Assert.That(comp.LowWindUpWarned, Is.False);

            // Авто-включение и повторное срабатывание при низком заводе.
            Assert.That(scarabSys.TryToggleRechargeGuidance((scarab, null)), Is.True);
            xformSys.SetCoordinates(scarab, origin);
            comp.WindUpSeconds = 76;
            comp.NextTick = timing.CurTime;
        });

        await pair.RunSeconds(1.1f);
        await server.WaitAssertion(() =>
            Assert.That(em.HasComponent<CogscarabRechargeGuidanceComponent>(scarab), Is.True));

        await server.WaitPost(() =>
        {
            em.DeleteEntity(map.MapUid);
            em.DeleteEntity(otherMap.MapUid);
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// Проверяет возрождение культиста в голема (живой/призрак, отказ без ума, сброс вещей), саморемонт/смерть голема и переплавку в SunriseBrassmaker.
    /// </summary>
    [Test]
    public async Task ClockworkGolemRevivalAndBrassmakerTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var server = pair.Server;
        var em = server.EntMan;
        var cultistSys = server.System<ClockworkCultistSystem>();
        var enchant = server.System<ClockworkItemEnchantSystem>();
        var damageSys = server.System<DamageableSystem>();
        var stackSys = server.System<SharedStackSystem>();
        var handsSys = server.System<SharedHandsSystem>();
        var minds = server.System<SharedMindSystem>();
        var interactSys = server.System<SharedInteractionSystem>();
        var lookupSys = server.System<EntityLookupSystem>();
        var invSys = server.System<InventorySystem>();
        var map = await pair.CreateTestMap();
        var coords = map.GridCoords;
        var player = pair.Player!;

        EntityUid golem = default, golemMind = default, held = default, backpack = default, brass = default;

        await server.WaitAssertion(() =>
        {
            // 1. Brassmaker: переплавка стали в латунь и отказ невалидного предмета.
            var maker = em.SpawnEntity("SunriseBrassmaker", coords);
            var canister = em.SpawnEntity("AirCanister", coords);
            interactSys.InteractUsing(em.SpawnEntity("MobHuman", coords), canister, maker, coords, checkCanInteract: false);
            Assert.That(em.Deleted(canister), Is.False);

            var steel = em.SpawnEntity("SheetSteel1", coords);
            stackSys.SetCount((steel, null), 9);
            var cultist = em.SpawnEntity("MobHuman", coords);
            Assert.That(cultistSys.TryConvertCultist(cultist, giveConversionItem: false), Is.True);
            Assert.That(handsSys.TryPickupAnyHand(cultist, maker), Is.True);
            em.EventBus.RaiseLocalEvent(maker, new AfterInteractEvent(cultist, maker, steel, coords, true));
            interactSys.UseInHandInteraction(cultist, maker, checkCanInteract: false);
            Assert.That(em.Deleted(steel) || em.IsQueuedForDeletion(steel) || em.GetComponent<StackComponent>(steel).Count < 9, Is.True);
            Assert.That(lookupSys.GetEntitiesInRange(coords, 1.5f)
                .Any(e => em.TryGetComponent<StackComponent>(e, out var s) && s.StackTypeId == "Brass"), Is.True);

            // 2. Возрождение культиста в голема: отказ без ума, сброс вещей, перенос ума и призрака.
            var noMind = em.SpawnEntity("MobHuman", coords);
            em.EnsureComponent<ClockworkCultistComponent>(noMind);
            server.System<MobStateSystem>().ChangeMobState(noMind, MobState.Dead);
            var shard = em.SpawnEntity("SunriseStrangeShard", coords);
            em.EnsureComponent<ActiveItemEnchantComponent>(shard).EnchantId = "ClockworkEnchantShardReconstruct";
            Assert.That(enchant.TryReviveCultistAsGolem((shard, em.GetComponent<ClockworkShardComponent>(shard)), noMind, cultist), Is.False);

            var corpse = em.SpawnEntity("MobHuman", coords);
            Assert.That(cultistSys.TryConvertCultist(corpse, giveConversionItem: false), Is.True);
            (golemMind, _) = minds.CreateMind(player.UserId, "Golem owner");
            minds.TransferTo(golemMind, corpse, ghostCheckOverride: true);
            held = em.SpawnEntity("Crowbar", coords);
            Assert.That(handsSys.TryPickupAnyHand(corpse, held), Is.True);
            em.EnsureComponent<UnremoveableComponent>(held).DeleteOnDrop = false;
            backpack = em.SpawnEntity("ClothingBackpack", coords);
            Assert.That(invSys.TryEquip(corpse, backpack, "back"), Is.True);
            server.System<MobStateSystem>().ChangeMobState(corpse, MobState.Dead);
            minds.Visit(golemMind, em.SpawnEntity("MobObserver", coords));

            Assert.That(enchant.TryReviveCultistAsGolem((shard, em.GetComponent<ClockworkShardComponent>(shard)), corpse, cultist), Is.True);
            golem = lookupSys.GetEntitiesInRange(coords, 2f).Single(e => em.HasComponent<ClockworkGolemComponent>(e));
            Assert.That(player.AttachedEntity, Is.EqualTo(golem));
            Assert.That(em.GetComponent<MindComponent>(golemMind).OwnedEntity, Is.EqualTo(golem));
            Assert.That(em.GetComponent<TransformComponent>(held).ParentUid, Is.Not.EqualTo(corpse));
            Assert.That(em.GetComponent<TransformComponent>(backpack).ParentUid, Is.Not.EqualTo(corpse));

            // Саморемонт латунью.
            damageSys.TryChangeDamage(golem, new DamageSpecifier { DamageDict = { ["Blunt"] = 45, ["Heat"] = 45 } }, ignoreResistances: true);
            brass = em.SpawnEntity("SheetBrass1", coords);
            stackSys.SetCount((brass, null), 5);
            Assert.That(handsSys.TryPickupAnyHand(golem, brass), Is.True);
            Assert.That(interactSys.InteractUsing(golem, brass, golem, em.GetComponent<TransformComponent>(golem).Coordinates, checkCanInteract: false), Is.True);
        });

        await pair.RunSeconds(1.5f);
        await server.WaitAssertion(() =>
        {
            Assert.That(em.GetComponent<StackComponent>(brass).Count, Is.LessThan(5));
            var repaired = damageSys.GetPositiveDamage((golem, em.GetComponent<DamageableComponent>(golem))).DamageDict;
            Assert.That(repaired["Blunt"].Float(), Is.LessThan(45f));
            Assert.That(repaired["Heat"].Float(), Is.LessThan(45f));

            damageSys.TryChangeDamage(golem, new DamageSpecifier { DamageDict = { ["Blunt"] = 1000 } }, ignoreResistances: true);
        });

        await pair.RunTicksSync(3);
        await server.WaitAssertion(() =>
        {
            Assert.That(em.Deleted(golem), Is.True);
            Assert.That(em.Deleted(golemMind), Is.False);
            Assert.That(em.Deleted(held), Is.False);
            Assert.That(em.Deleted(backpack), Is.False);
            Assert.That(em.Deleted(brass), Is.False);
            var remains = lookupSys.GetEntitiesInRange(coords, 1.5f)
                .Count(e => em.GetComponent<MetaDataComponent>(e).EntityPrototype?.ID == "SunriseClockworkGolemRemains");
            Assert.That(remains, Is.EqualTo(1));
        });

        await pair.CleanReturnAsync();
    }

    [TestCase("WeaponPistolMk58", false)]
    [TestCase("WeaponEnergyCrossbow", true)]
    public async Task GolemCanOnlyFireGunsWithBigTrigger(string prototype, bool bigTrigger)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid golem = default, gun = default;

        await server.WaitAssertion(() =>
        {
            golem = em.SpawnEntity("SunriseMobClockworkGolem", map.GridCoords);
            gun = em.SpawnEntity(prototype, map.GridCoords);
            Assert.That(server.System<SharedHandsSystem>().TryPickupAnyHand(golem, gun), Is.True);
        });

        await pair.RunSeconds(0.3f);

        await server.WaitAssertion(() =>
        {
            var gunComp = em.GetComponent<GunComponent>(gun);
            var guns = server.System<SharedGunSystem>();
            if (em.TryGetComponent<ChamberMagazineAmmoProviderComponent>(gun, out var chamber))
            {
                if (chamber.BoltClosed == false)
                    guns.UseChambered(gun, chamber, golem);

                Assert.That(guns.GetChamberEntity(gun), Is.Not.Null);
            }

            Assert.That(gunComp.BigTrigger, Is.EqualTo(bigTrigger));
            Assert.That(guns.CanShoot(gunComp), Is.True);

            var ammoBefore = guns.GetAmmoCount(gun);
            Assert.That(ammoBefore, Is.Positive);
            var target = map.GridCoords.Offset(new Vector2(3, 0));
            var fired = guns.AttemptShoot(golem, (gun, gunComp), target);
            Assert.That(fired, Is.EqualTo(bigTrigger));
            Assert.That(guns.GetAmmoCount(gun), Is.EqualTo(ammoBefore - (bigTrigger ? 1 : 0)));

            if (!bigTrigger)
            {
                Assert.That(em.RemoveComponent<ThickFingersComponent>(golem), Is.True);
                Assert.That(guns.AttemptShoot(golem, (gun, gunComp), target), Is.True);
                Assert.That(guns.GetAmmoCount(gun), Is.EqualTo(ammoBefore - 1));
            }
        });

        await pair.CleanReturnAsync();
    }

    [TestCase("SunriseMobClockworkGolem", null)]
    [TestCase("MobHuman", "InsulatedGlovesAtmos")]
    public async Task BlockedShotShowsOnePopupPerTriggerPress(string shooterPrototype, string? glovesPrototype)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var client = pair.Client;
        var map = await pair.CreateTestMap();
        var server = pair.Server;
        var em = server.EntMan;
        EntityUid shooter = default, gun = default;

        await server.WaitAssertion(() =>
        {
            shooter = em.SpawnEntity(shooterPrototype, map.GridCoords);
            if (glovesPrototype != null)
            {
                var gloves = em.SpawnEntity(glovesPrototype, map.GridCoords);
                Assert.That(server.System<InventorySystem>().TryEquip(shooter, gloves, "gloves"), Is.True);
            }

            gun = em.SpawnEntity("WeaponPistolMk58", map.GridCoords);
            Assert.That(server.System<SharedHandsSystem>().TryPickupAnyHand(shooter, gun), Is.True);
            server.PlayerMan.SetAttachedEntity(pair.Player!, shooter);
        });

        await pair.RunSeconds(0.5f);
        var clientShooter = pair.ToClientUid(shooter);
        var clientGun = pair.ToClientUid(gun);
        var guns = client.System<SharedGunSystem>();
        var popups = client.System<PopupSystem>();
        var input = client.System<InputSystem>();
        var inputManager = client.ResolveDependency<IInputManager>();
        var fireKey = EngineKeyFunctions.Use;

        void AttemptShot()
        {
            Assert.That(guns.AttemptShoot(clientShooter, (clientGun, client.EntMan.GetComponent<GunComponent>(clientGun)),
                map.CGridCoords.Offset(new Vector2(3, 0))), Is.False);
        }

        void ReleaseTrigger()
        {
            input.CmdStates.SetState(fireKey, BoundKeyState.Up);
            inputManager.ViewportKeyEvent(null, new BoundKeyEventArgs(fireKey, BoundKeyState.Up, default, false));
        }

        int CountBlockedShotPopups()
        {
            var message = Loc.GetString("gun-Insulated-gloves");
            return popups.WorldLabels
                .Where(label => label.Text.Contains(message, StringComparison.Ordinal))
                .Sum(label => label.Repeats);
        }

        await client.WaitAssertion(() =>
        {
            input.CmdStates.SetState(fireKey, BoundKeyState.Down);
            AttemptShot();
            Assert.That(CountBlockedShotPopups(), Is.EqualTo(1));
        });

        await pair.RunTicksSync(3);
        await client.WaitAssertion(() =>
        {
            AttemptShot();
            Assert.That(CountBlockedShotPopups(), Is.EqualTo(1));

            ReleaseTrigger();
            input.CmdStates.SetState(fireKey, BoundKeyState.Down);
            AttemptShot();
            Assert.That(CountBlockedShotPopups(), Is.EqualTo(2));
            ReleaseTrigger();
        });

        await pair.CleanReturnAsync();
    }

    [TestCase("SunriseMobClockworkGolem", "ShardGlass", true)]
    [TestCase("SunriseMobClockworkGolem", "ShardGlassReinforced", true)]
    [TestCase("SunriseMobClockworkGolem", "ShardGlassPlasma", true)]
    [TestCase("SunriseMobClockworkGolem", "ShardGlassUranium", true)]
    [TestCase("SunriseMobClockworkGolem", "ShardGlassClockwork", true)]
    [TestCase("MobHuman", "ShardGlass", false)]
    [TestCase("SunriseMobClockworkGolem", "MousetrapArmed", true)]
    [TestCase("MobHuman", "MousetrapArmed", false)]
    public async Task GolemIsProtectedFromPreventableStepTriggers(string mobPrototype, string hazardPrototype, bool immune)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        var damage = server.System<DamageableSystem>();
        var mover = server.System<SharedMoverController>();
        var start = map.GridCoords.Offset(new Vector2(0.5f, 0.5f));
        var hazardCoords = start.Offset(Vector2.UnitX);
        EntityUid mob = default, hazard = default;

        await server.WaitPost(() =>
        {
            ClockworkTestSetup.EnsureFloor(server.System<SharedMapSystem>(),
                server.ResolveDependency<ITileDefinitionManager>(), map.Grid, start, 4);
            server.System<GravitySystem>().EnableGravity(map.Grid);
            mob = em.SpawnEntity(mobPrototype, start);
            hazard = em.SpawnEntity(hazardPrototype, hazardCoords);
        });

        await pair.RunTicksSync(2);
        await server.WaitPost(() => mover.SetVelocityDirection((mob, em.GetComponent<InputMoverComponent>(mob)),
            Direction.East, subTick: 0, enabled: true));
        await pair.RunSeconds(0.7f);

        await server.WaitAssertion(() =>
        {
            mover.SetVelocityDirection((mob, em.GetComponent<InputMoverComponent>(mob)),
                Direction.East, subTick: 0, enabled: false);
            var totalDamage = damage.GetPositiveDamage((mob, em.GetComponent<DamageableComponent>(mob))).GetTotal().Float();
            if (immune)
            {
                Assert.That(totalDamage, Is.Zero);
                Assert.That(em.GetComponent<TransformComponent>(mob).LocalPosition.X, Is.GreaterThanOrEqualTo(hazardCoords.Position.X));
            }
            else
            {
                Assert.That(totalDamage, Is.Positive);
            }

            if (hazardPrototype == "MousetrapArmed")
                Assert.That(em.GetComponent<ItemToggleComponent>(hazard).Activated, Is.EqualTo(immune));
            else
                Assert.That(em.Deleted(hazard), Is.EqualTo(!immune));
        });

        await pair.CleanReturnAsync();
    }
}
