using System;
using System.Linq;
using Content.Server._Sunrise.TTS;
using Content.Shared._Sunrise.Humanoid;
using Content.Shared._Sunrise.TTS;
using Content.Shared.Chat.TypingIndicator;
using System.Numerics;
using Content.Server._Sunrise.ClockworkCult;
using Content.Server._Sunrise.ClockworkCult.Items;
using Content.Server._Sunrise.ClockworkCult.Mobs;
using Content.Server._Sunrise.ClockworkCult.Structures;
using Content.Server.Ghost.Roles;
using Content.Server.Ghost.Roles.Components;
using Content.Server.Station.Systems;
using Content.Shared._Sunrise.ClockworkCult;
using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared._Sunrise.ClockworkCult.ItemEnchant;
using Content.Shared._Sunrise.Disguise;
using Content.Shared._Sunrise.ItemEnchant;
using Content.Shared._Sunrise.Hands;
using Content.Shared.Materials;
using Content.Shared.Movement.Events;
using Content.Shared.Silicons.Borgs;
using Content.Shared._Sunrise.RadialConstruction;
using Content.Shared._Sunrise.Weapons.Ranged;
using Content.Shared.StepTrigger.Components;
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
using Content.Shared.Mind;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Systems;
using Content.Shared.Silicons.Borgs.Components;
using Content.Shared.Stacks;
using Content.Shared.Station.Components;
using Robust.Server.Player;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests._Sunrise.ClockworkCult;

[TestFixture]
public sealed class ClockworkCogscarabAndGolemTest
{
    private static readonly ProtoId<AlertPrototype> WindUpAlertId = "SunriseCogscarabWindUp";

    internal static void AssertConstructVoice(IEntityManager em, EntityUid mob, string voice)
    {
        var tts = em.GetComponent<TTSComponent>(mob);
        Assert.That(tts.VoicePrototypeId?.Id, Is.EqualTo(voice));
        Assert.That(tts.Effect, Is.EqualTo("robot"));
        var transform = new TransformSpeakerVoiceEvent(mob, tts.VoicePrototypeId!.Value, tts.Effect);
        em.EventBus.RaiseLocalEvent(mob, transform);
        Assert.That(transform.VoiceId.Id, Is.EqualTo(voice));
        Assert.That(transform.Effect, Is.EqualTo("robot"));
    }

    private static void AddStationArea(IEntityManager em, EntityUid grid)
    {
        var station = em.SpawnEntity(null, new EntityCoordinates(grid, 0, 0));
        em.AddComponent<StationDataComponent>(station);
        em.System<StationSystem>().AddGridToStation(station, grid);
    }

    /// <summary>
    /// Проверяет жизненный цикл когскараба: разрядка/урон при 0с, подзавод у маяка (гаечный ключ не заряжает),
    /// скрытие, запрет строить фабрикатор, подбор культистом с сохранением пилота/модулей и автоматическая выдача роли фабрикатором.
    /// </summary>
    [Test]
    public async Task CogscarabLifecyclePickupAndFabricatorTest()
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
            fabricator = em.SpawnEntity("SunriseCogscarabFabricator", coords);
            var fab = em.GetComponent<CogscarabFabricatorComponent>(fabricator);
            fab.MaxActiveDrones = 1;
            Assert.That(em.HasComponent<GhostRoleComponent>(fabricator), Is.False);
            fab.NextProduction = server.ResolveDependency<IGameTiming>().CurTime;
        });
        await pair.RunTicksSync(3);
        await server.WaitAssertion(() =>
        {
            var nonCultist = em.SpawnEntity("MobHuman", coords);
            var ghostRole = em.GetComponent<GhostRoleComponent>(fabricator);
            var playerSession = playerMan.Sessions.First();
            Assert.That(ghostRoleSys.Takeover(playerSession, ghostRole.Identifier), Is.True);
            mind = mindSys.GetMind(playerSession.UserId)!.Value;
            scarab = em.GetComponent<MindComponent>(mind).OwnedEntity!.Value;
            Assert.That(em.HasComponent<GhostRoleComponent>(fabricator), Is.False);
            Assert.That(ghostRoleSys.Takeover(playerSession, ghostRole.Identifier), Is.False);
            Assert.That(em.GetComponent<CogscarabFabricatorComponent>(fabricator).ProducedEntities.Single(), Is.EqualTo(scarab));
            Assert.That(em.GetComponent<MetaDataComponent>(scarab).EntityPrototype?.ID, Is.EqualTo("SunriseMobCogscarab"));
            Assert.That(containerSys.IsEntityInContainer(scarab), Is.False);
            Assert.That(em.GetComponent<TransformComponent>(scarab).ParentUid, Is.EqualTo(map.Grid.Owner));

            var chassis = em.GetComponent<BorgChassisComponent>(scarab);
            Assert.That(chassis.Active, Is.True);
            Assert.That(chassis.ModuleContainer.ContainedEntities.Count, Is.EqualTo(3));
            modules = chassis.ModuleContainer.ContainedEntities.ToArray();
            Assert.That(em.GetComponent<ClockworkCultistComponent>(scarab).PrepareMagicAction, Is.Not.Null);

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
            var move = new MoveInputEvent((scarab, em.GetComponent<InputMoverComponent>(scarab)),
                default, Direction.North, true);
            em.EventBus.RaiseLocalEvent(scarab, ref move);
            Assert.That(em.GetComponent<Content.Server.Resist.CanEscapeInventoryComponent>(scarab).IsEscaping, Is.True);
        });

        await pair.RunSeconds(5.3f);
        await server.WaitAssertion(() =>
        {
            Assert.That(hands.IsHolding(cultist, scarab), Is.False);
            Assert.That(containerSys.IsEntityInContainer(scarab), Is.False);
            Assert.That(pair.Player!.AttachedEntity, Is.EqualTo(scarab));
            Assert.That(em.GetComponent<BorgChassisComponent>(scarab).ModuleContainer.ContainedEntities, Is.EqualTo(modules));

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

            Assert.That(em.GetComponent<CogscarabComponent>(scarab).Fabricator, Is.EqualTo(fabricator));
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
            var fab = em.GetComponent<CogscarabFabricatorComponent>(fabricator);
            Assert.That(fab.ProducedEntities, Is.Empty);
            Assert.That(fab.ReadySlots, Is.Zero);
            Assert.That(fab.NextProduction, Is.GreaterThan(server.ResolveDependency<IGameTiming>().CurTime + TimeSpan.FromSeconds(119)));
            fab.NextProduction = server.ResolveDependency<IGameTiming>().CurTime;
        });
        await pair.RunTicksSync(3);
        await server.WaitAssertion(() =>
        {
            Assert.That(em.HasComponent<GhostRoleComponent>(fabricator), Is.True);
            Assert.That(em.GetComponent<CogscarabFabricatorComponent>(fabricator).ReadySlots, Is.EqualTo(1));
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task FabricatorAccumulatesTwoSlotsAndKeepsTheSecondAvailable()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var server = pair.Server;
        var em = server.EntMan;
        var timing = server.ResolveDependency<IGameTiming>();
        var map = await pair.CreateTestMap();
        var roles = server.System<GhostRoleSystem>();
        EntityUid uid = default;
        await server.WaitAssertion(() =>
        {
            uid = em.SpawnEntity("SunriseCogscarabFabricator", map.GridCoords);
            var fab = em.GetComponent<CogscarabFabricatorComponent>(uid);
            Assert.That(fab.NextProduction, Is.EqualTo(timing.CurTime + TimeSpan.FromSeconds(120)));
            fab.ProductionInterval = 0.1f;
            fab.NextProduction = timing.CurTime;
        });
        await pair.RunSeconds(0.5f);
        await server.WaitAssertion(() =>
        {
            var fab = em.GetComponent<CogscarabFabricatorComponent>(uid);
            Assert.That(fab.ReadySlots, Is.EqualTo(2));
            Assert.That(fab.ProducedEntities, Is.Empty);
            var role = em.GetComponent<GhostRoleComponent>(uid);
            Assert.That(roles.Takeover(server.ResolveDependency<IPlayerManager>().Sessions.First(), role.Identifier), Is.True);
            Assert.That(fab.ReadySlots, Is.EqualTo(1));
            Assert.That(fab.OccupiedSlots, Is.EqualTo(2));
            Assert.That(roles.GhostRoles.Any(entry => entry.Owner == uid), Is.True);
            var scarab = fab.ProducedEntities.Single();
            em.DeleteEntity(uid);
            Assert.That(roles.GhostRoles.Any(entry => entry.Owner == uid), Is.False);
            Assert.That(em.GetComponent<CogscarabComponent>(scarab).Fabricator, Is.Null);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task GripperEnchantRequiresHeldItem()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        var hands = server.System<SharedHandsSystem>();
        var magic = server.System<ClockworkItemEnchantSystem>();
        var borgs = server.System<SharedBorgSystem>();
        EntityUid scarab = default, shard = default, gripper = default;
        await server.WaitAssertion(() =>
        {
            scarab = em.SpawnEntity("SunriseMobCogscarab", map.GridCoords);
            var minds = server.System<SharedMindSystem>();
            var (mind, _) = minds.CreateMind(null, "Scarab");
            minds.TransferTo(mind, scarab);
            var chassis = em.GetComponent<BorgChassisComponent>(scarab);
            gripper = chassis.ModuleContainer.ContainedEntities.Single(uid =>
                em.GetComponent<MetaDataComponent>(uid).EntityPrototype?.ID == "SunriseBorgModuleClockworkGripper");
            borgs.SelectModule(scarab, gripper);
            var cult = em.GetComponent<ClockworkCultistComponent>(scarab);
            Assert.That(magic.CanToggleMidasAura(scarab, quiet: true), Is.False);
            Assert.That(server.System<HandSpellSystem>().CanToggleHandSpell(scarab, cult.MidasSpellPrototype), Is.False);
            var heart = em.SpawnEntity("SunriseHeartOfRatvar", map.GridCoords);
            em.GetComponent<HeartOfRatvarComponent>(heart).CurseDial = false;
            Assert.That(magic.CanPrepareMagic(scarab, quiet: true), Is.False);
            Assert.That(magic.CanEnchant(heart, "ClockworkEnchantHeartEmp", scarab, quiet: true), Is.False);
            em.DeleteEntity(heart);
            shard = em.SpawnEntity("SunriseStrangeShard", map.GridCoords);
            Assert.That(hands.TryPickupAnyHand(scarab, shard), Is.True);
            Assert.That(magic.TryPrepareMagic(scarab, cult.PrepareMagicAction!.Value), Is.True);
            Assert.That(magic.CanEnchant(shard, "ClockworkEnchantShardEmp", scarab), Is.True);
            magic.StartEnchantingItem(scarab, shard, "ClockworkEnchantShardEmp");
            borgs.UnselectModule(scarab);
            Assert.That(magic.CanEnchant(shard, "ClockworkEnchantShardEmp", scarab, quiet: true), Is.False);
        });

        await pair.RunSeconds(5.3f);
        await server.WaitAssertion(() =>
        {
            Assert.That(em.HasComponent<ActiveItemEnchantComponent>(shard), Is.False);
            borgs.SelectModule(scarab, gripper);
            Assert.That(hands.IsHolding(scarab, shard), Is.True);
            magic.StartEnchantingItem(scarab, shard, "ClockworkEnchantShardEmp");
        });
        await pair.RunSeconds(5.3f);
        await server.WaitAssertion(() => Assert.That(em.HasComponent<ActiveItemEnchantComponent>(shard), Is.True));
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task FabricatorRestartsIntervalOnReveal()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var em = server.EntMan;
        var disguise = server.System<DisguiseSystem>();
        var timing = server.ResolveDependency<IGameTiming>();
        var map = await pair.CreateTestMap();
        EntityUid uid = default;
        await server.WaitAssertion(() =>
        {
            uid = em.SpawnEntity("SunriseCogscarabFabricator", map.GridCoords);
            var fab = em.GetComponent<CogscarabFabricatorComponent>(uid);
            fab.MaxActiveDrones = 1;
            fab.NextProduction = timing.CurTime + TimeSpan.FromSeconds(1);
            Assert.That(disguise.TryDisguise(uid, "LockerSteel"), Is.True);
        });
        await pair.RunSeconds(2);
        await server.WaitAssertion(() =>
        {
            var fab = em.GetComponent<CogscarabFabricatorComponent>(uid);
            Assert.That(fab.ProducedEntities, Is.Empty);
            Assert.That(disguise.TryRevealDisguise(uid), Is.True);
            Assert.That(fab.NextProduction, Is.EqualTo(timing.CurTime + TimeSpan.FromSeconds(120)));
            fab.NextProduction = timing.CurTime;
        });
        await pair.RunTicksSync(3);
        await server.WaitAssertion(() =>
        {
            var fab = em.GetComponent<CogscarabFabricatorComponent>(uid);
            Assert.That(fab.ProducedEntities, Is.Empty);
            Assert.That(fab.ReadySlots, Is.EqualTo(1));
            Assert.That(em.HasComponent<GhostRoleComponent>(uid), Is.True);
            Assert.That(disguise.TryDisguise(uid, "TableWood"), Is.True);
            Assert.That(em.HasComponent<GhostRoleComponent>(uid), Is.False);
            fab.NextProduction = timing.CurTime;
            Assert.That(disguise.TryRevealDisguise(uid), Is.True);
            Assert.That(fab.NextProduction, Is.EqualTo(timing.CurTime + TimeSpan.FromSeconds(120)));
            Assert.That(fab.ReadySlots, Is.EqualTo(1));
            Assert.That(em.HasComponent<GhostRoleComponent>(uid), Is.True);

            var takeRole = new TakeGhostRoleEvent(pair.Player!);
            em.EventBus.RaiseLocalEvent(uid, ref takeRole);
            Assert.That(takeRole.TookRole, Is.True);
            Assert.That(fab.ReadySlots, Is.Zero);
            Assert.That(fab.ProducedEntities, Has.Count.EqualTo(1));
            Assert.That(em.HasComponent<CogscarabComponent>(fab.ProducedEntities[0]), Is.True);
            Assert.That(em.HasComponent<GhostRoleComponent>(uid), Is.False);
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
            AssertConstructVoice(em, activeScarab, "AdventureCore");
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

    [Test]
    public async Task BrassmakerKeepsRemainderAndFillsHeldStackOnce()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        var coords = map.GridCoords;
        var system = server.System<ClockworkBrassmakerSystem>();
        await server.WaitAssertion(() =>
        {
            var user = em.SpawnEntity("MobHuman", coords);
            Assert.That(server.System<ClockworkCultistSystem>().TryConvertCultist(user, giveConversionItem: false), Is.True);
            var maker = em.SpawnEntity("SunriseBrassmaker", coords);
            var comp = em.GetComponent<ClockworkBrassmakerComponent>(maker);
            var hands = server.System<SharedHandsSystem>();
            var stack = em.SpawnEntity("SheetBrass1", coords);
            Assert.That(hands.TryPickupAnyHand(user, maker), Is.True);
            Assert.That(hands.TryPickupAnyHand(user, stack), Is.True);
            foreach (var prototype in new[] { "MobMouse", "SunriseClockworkSlab", "SunriseStrangeShard" })
            {
                var excluded = em.SpawnEntity(prototype, coords);
                em.EnsureComponent<PhysicalCompositionComponent>(excluded).MaterialComposition[comp.SteelMaterialId] = 400;
                Assert.That(system.TryCollect((maker, comp), user, excluded, coords), Is.False);
            }

            var steel = em.SpawnEntity("SheetSteel1", coords);
            server.System<SharedStackSystem>().SetCount((steel, null), 9);
            Assert.That(system.TryCollect((maker, comp), user, steel, coords), Is.True);
            Assert.That(system.TryProduceBrass((maker, comp), user), Is.True);
            Assert.That(system.TryProduceBrass((maker, comp), user), Is.False);
            Assert.That(em.GetComponent<StackComponent>(stack).Count, Is.EqualTo(3));
            Assert.That(comp.StoredSteel, Is.EqualTo(100));
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// Проверяет возрождение культиста в голема (живой/призрак, отказ без ума, сброс вещей), саморемонт/смерть голема и переплавку в SunriseBrassmaker.
    /// </summary>
    [TestCase(true)]
    [TestCase(false)]
    public async Task ClockworkGolemRevivalAndBrassmakerTest(bool hasCorpseVoice)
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

            // 2. Возрождение культиста в голема незачарованным осколком: отказ некультисту, гост-роль без ума, сброс вещей, перенос ума и призрака.
            var nonCultist = em.SpawnEntity("MobHuman", coords);
            var noMind = em.SpawnEntity("MobHuman", coords);
            em.EnsureComponent<ClockworkCultistComponent>(noMind);
            server.System<MobStateSystem>().ChangeMobState(noMind, MobState.Dead);
            var ghostRoleShard = em.SpawnEntity("SunriseStrangeShard", coords);
            Assert.That(enchant.TryReviveCultistAsGolem((ghostRoleShard, em.GetComponent<ClockworkShardComponent>(ghostRoleShard)), noMind, nonCultist), Is.False);
            Assert.That(enchant.TryReviveCultistAsGolem((ghostRoleShard, em.GetComponent<ClockworkShardComponent>(ghostRoleShard)), noMind, cultist), Is.True);
            var ghostRoleGolem = lookupSys.GetEntitiesInRange(coords, 2f).Single(e => em.HasComponent<ClockworkGolemComponent>(e));
            Assert.That(em.HasComponent<GhostTakeoverAvailableComponent>(ghostRoleGolem), Is.True);
            Assert.That(em.HasComponent<GhostRoleComponent>(ghostRoleGolem), Is.True);
            em.DeleteEntity(ghostRoleGolem);
            em.DeleteEntity(nonCultist);

            var shard = em.SpawnEntity("SunriseStrangeShard", coords);
            var corpse = em.SpawnEntity("MobHuman", coords);
            var corpseTts = em.GetComponent<TTSComponent>(corpse);
            corpseTts.VoicePrototypeId = hasCorpseVoice ? "Sentrybot" : null;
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
            var expectedVoice = hasCorpseVoice ? "Sentrybot" : "Portal2FactCore";
            AssertConstructVoice(em, golem, expectedVoice);
            var profile = server.System<SunriseHumanoidProfileSystem>();
            profile.SetTTSVoice(golem, default);
            AssertConstructVoice(em, golem, expectedVoice);
            profile.SetTTSVoice(golem, "AdventureCore");
            AssertConstructVoice(em, golem, "AdventureCore");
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
}
