using System.Linq;
using System.Numerics;
using Content.Server._Sunrise.ClockworkCult;
using Content.Server.Decals;
using Content.Server._Sunrise.WorldConversion;
using Content.Server.Ghost.Roles;
using Content.Server.Ghost.Roles.Components;
using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared._Sunrise.Emp;
using Content.Shared._Sunrise.VentCraw;
using Content.Shared.ActionBlocker;
using Content.Shared.Alert;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.Decals;
using Content.Shared.Emp;
using Content.Shared.Examine;
using Content.Shared.Flash.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Interaction.Events;
using Content.Shared.Inventory;
using Content.Shared.Maps;
using Content.Shared.Mind;
using Content.Shared.Power.Components;
using Content.Shared.PowerCell.Components;
using Content.Shared.Silicons.Borgs.Components;
using Content.Shared.Silicons.Laws.Components;
using Content.Shared.Stacks;
using Content.Shared.Weapons.Melee;
using Content.Shared.Weapons.Reflect;
using Content.Shared.Wires;
using Robust.Server.Player;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Sunrise.ClockworkCult;

[TestFixture]
public sealed class ClockworkCogscarabAndGolemTest
{
    [TestCase("SunriseMobClockworkGolem", "SunriseClockworkGolemRemains", false)]
    [TestCase("SunriseMobClockworkGolem", "SunriseClockworkGolemRemains", true)]
    [TestCase("SunriseMobClockworkMarauder", "SunriseFallenArmor", false)]
    [TestCase("SunriseMobClockworkMarauder", "SunriseFallenArmor", true)]
    [TestCase("SunriseMobCogscarab", null, false)]
    [TestCase("SunriseMobCogscarab", null, true)]
    public async Task RepeatedDeathSignalDoesNotDuplicateRemains(string prototype, string remains, bool overkill)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var coords = (await pair.CreateTestMap()).GridCoords;
        EntityUid mob = default;
        await server.WaitAssertion(() =>
        {
            mob = em.SpawnEntity(prototype, coords);
            if (overkill)
                server.System<DamageableSystem>().TryChangeDamage(mob,
                    new DamageSpecifier { DamageDict = { ["Blunt"] = 1000 } },
                    ignoreResistances: true, ignoreVariance: true);
            else
                server.System<Content.Shared.Mobs.Systems.MobStateSystem>().ChangeMobState(mob, Content.Shared.Mobs.MobState.Dead);
            if (remains != null)
                Assert.That(server.System<EntityLookupSystem>().GetEntitiesInRange(coords, 2)
                    .Count(uid => em.GetComponent<MetaDataComponent>(uid).EntityPrototype?.ID == remains), Is.EqualTo(1));
        });
        await pair.RunTicksSync(3);
        await server.WaitAssertion(() =>
        {
            Assert.That(em.Deleted(mob), Is.True);
            if (remains != null)
                Assert.That(server.System<EntityLookupSystem>().GetEntitiesInRange(coords, 2)
                    .Count(uid => em.GetComponent<MetaDataComponent>(uid).EntityPrototype?.ID == remains), Is.EqualTo(1));
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task OrdinarySmoothingDoesNotReceiveSecretDoorVisibility()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var client = pair.Client;
        await client.WaitPost(() =>
        {
            var em = client.EntMan;
            var uid = em.SpawnEntity("WallSolid", MapCoordinates.Nullspace);
            var sprites = client.System<Robust.Client.GameObjects.SpriteSystem>();
            var sprite = em.GetComponent<Robust.Client.GameObjects.SpriteComponent>(uid);
            var corners = sprite.AllLayers.Where(layer => layer.Visible).ToArray();
            Assert.That(corners, Is.Not.Empty);
            var doorLayer = sprites.LayerMapReserve((uid, sprite), Content.Shared.Doors.Components.DoorVisualLayers.Base);
            sprites.LayerSetSprite((uid, sprite), doorLayer,
                new Robust.Shared.Utility.SpriteSpecifier.Rsi(new Robust.Shared.Utility.ResPath("_Sunrise/Structures/Doors/secret_door.rsi"), "closed"));
            em.AddComponent<Content.Shared.Doors.Components.DoorComponent>(uid);
            em.EnsureComponent<AppearanceComponent>(uid);
            var appearance = client.System<Robust.Client.GameObjects.AppearanceSystem>();
            appearance.SetData(uid, Content.Shared.Doors.Components.DoorVisuals.State, Content.Shared.Doors.Components.DoorState.Open);
            appearance.OnChangeData(uid, sprite);
            Assert.That(corners.All(layer => layer.Visible), Is.True);
            em.DeleteEntity(uid);
        });
        await pair.CleanReturnAsync();
    }

    [TestCase("SolidSecretDoor", true)]
    [TestCase("SolidSecretDoor", false)]
    [TestCase("WallClockFalse", true)]
    [TestCase("WallClockFalse", false)]
    public async Task SecretDoorUsesSmoothedCornersAndGridOrientation(string prototype, bool vertical)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var server = pair.Server;
        var client = pair.Client;
        var map = await pair.CreateTestMap();
        EntityUid door = default;
        await server.WaitPost(() =>
        {
            ClockworkTestSetup.EnsureFloor(server.System<SharedMapSystem>(), server.ResolveDependency<ITileDefinitionManager>(),
                map.Grid, map.GridCoords, 2);
            door = server.EntMan.SpawnEntity(prototype, map.GridCoords);
            var offset = vertical ? Vector2.UnitY : Vector2.UnitX;
            server.EntMan.SpawnEntity("WallSolid", map.GridCoords.Offset(offset));
            server.EntMan.SpawnEntity("WallSolid", map.GridCoords.Offset(-offset));
            server.EntMan.SpawnEntity("WallSolid", map.GridCoords.Offset(Vector2.One));
            server.System<SharedTransformSystem>().SetLocalRotation(map.Grid, Angle.FromDegrees(45));
        });
        await pair.RunTicksSync(10);
        var uid = client.EntMan.GetEntity(server.EntMan.GetNetEntity(door));
        await client.WaitPost(() =>
        {
            var em = client.EntMan;
            var sprite = em.GetComponent<Robust.Client.GameObjects.SpriteComponent>(uid);
            var sprites = client.System<Robust.Client.GameObjects.SpriteSystem>();
            client.System<Content.Client.IconSmoothing.IconSmoothSystem>().FrameUpdate(0);
            var appearance = client.System<Robust.Client.GameObjects.AppearanceSystem>();
            Assert.That(sprites.LayerMapTryGet((uid, sprite), Content.Shared.Doors.Components.DoorVisualLayers.Base,
                out var baseLayer, false), Is.True);
            appearance.SetData(uid, Content.Shared.Doors.Components.DoorVisuals.State, Content.Shared.Doors.Components.DoorState.Closed);
            appearance.OnChangeData(uid, sprite);
            var corners = sprite.AllLayers.Where(layer => layer.Visible).ToArray();
            Assert.That(corners.Length, Is.EqualTo(4));
            Assert.That(sprite[baseLayer].Visible, Is.False);
            appearance.SetData(uid, Content.Shared.Doors.Components.DoorVisuals.State, Content.Shared.Doors.Components.DoorState.Open);
            appearance.OnChangeData(uid, sprite);
            Assert.That(sprite[baseLayer].Visible, Is.True);
            Assert.That(corners.All(layer => !layer.Visible), Is.True);
            Assert.That(sprite[baseLayer].DirOffset, Is.EqualTo(vertical
                ? Robust.Client.GameObjects.SpriteComponent.DirectionOffset.Clockwise
                : Robust.Client.GameObjects.SpriteComponent.DirectionOffset.None));
            appearance.SetData(uid, Content.Shared.Doors.Components.DoorVisuals.State, Content.Shared.Doors.Components.DoorState.Closed);
            appearance.OnChangeData(uid, sprite);
            Assert.That(corners.All(layer => layer.Visible), Is.True);
            Assert.That(sprite[baseLayer].Visible, Is.False);
            var freshDoor = em.SpawnEntity(prototype, em.GetComponent<TransformComponent>(uid).Coordinates);
            var freshSprite = em.GetComponent<Robust.Client.GameObjects.SpriteComponent>(freshDoor);
            Assert.That(sprites.LayerMapTryGet((freshDoor, freshSprite), Content.Shared.Doors.Components.DoorVisualLayers.Base,
                out var freshBase, false), Is.True);
            appearance.SetData(freshDoor, Content.Shared.Doors.Components.DoorVisuals.State, Content.Shared.Doors.Components.DoorState.Open);
            appearance.OnChangeData(freshDoor, freshSprite);
            client.System<Content.Client.IconSmoothing.IconSmoothSystem>().FrameUpdate(0);
            Assert.That(freshSprite[freshBase].DirOffset, Is.EqualTo(vertical
                ? Robust.Client.GameObjects.SpriteComponent.DirectionOffset.Clockwise
                : Robust.Client.GameObjects.SpriteComponent.DirectionOffset.None), "smoothing after appearance refreshes orientation");
            em.DeleteEntity(freshDoor);
        });
        await pair.CleanReturnAsync();
    }

    private static readonly ProtoId<AlertPrototype> WindUpAlertId = "SunriseCogscarabWindUp";

    [TestCase(false, false)]
    [TestCase(true, false)]
    [TestCase(false, true)]
    public async Task ReconstructionReturnsConnectedOwnerOrOpensGhostRole(bool ghost, bool disconnect)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Destructive = disconnect });
        var server = pair.Server;
        var em = server.EntMan;
        var coords = (await pair.CreateTestMap()).GridCoords;
        var minds = server.System<SharedMindSystem>();
        var player = pair.Player!;
        EntityUid corpse = default;
        EntityUid createdGolem = default;
        EntityUid mind = default;
        EntityUid shard = default;
        EntityUid held = default;
        EntityUid backpack = default;
        await server.WaitAssertion(() =>
        {
            corpse = em.SpawnEntity("MobHuman", coords);
            Assert.That(server.System<ClockworkCultistSystem>().TryConvertCultist(corpse, giveConversionItem: false), Is.True);
            (mind, _) = minds.CreateMind(player.UserId, "Golem owner");
            minds.TransferTo(mind, corpse, ghostCheckOverride: true);
            held = em.SpawnEntity("Crowbar", coords);
            Assert.That(server.System<SharedHandsSystem>().TryPickupAnyHand(corpse, held), Is.True);
            em.EnsureComponent<Content.Shared.Interaction.Components.UnremoveableComponent>(held).DeleteOnDrop = false;
            backpack = em.SpawnEntity("ClothingBackpack", coords);
            Assert.That(server.System<InventorySystem>().TryEquip(corpse, backpack, "back"), Is.True);
            server.System<Content.Shared.Mobs.Systems.MobStateSystem>().ChangeMobState(corpse, Content.Shared.Mobs.MobState.Dead);
            if (ghost)
                minds.Visit(mind, em.SpawnEntity("MobObserver", coords));
            shard = em.SpawnEntity("SunriseStrangeShard", coords);
            em.EnsureComponent<Content.Shared._Sunrise.ItemEnchant.ActiveItemEnchantComponent>(shard).EnchantId = "ClockworkEnchantShardReconstruct";
        });
        if (disconnect)
        {
            await pair.Client.WaitPost(() => pair.Client.ResolveDependency<Robust.Shared.Network.IClientNetManager>()
                .ClientDisconnect("Golem reconstruction test"));
            await pair.RunTicksSync(5);
            await server.WaitAssertion(() => Assert.That(server.ResolveDependency<IPlayerManager>()
                .TryGetSessionById(player.UserId, out _), Is.False));
        }
        await server.WaitAssertion(() =>
        {
            var user = em.SpawnEntity("MobHuman", coords);
            em.EnsureComponent<ClockworkCultistComponent>(user);
            var enchant = server.System<Content.Shared._Sunrise.ClockworkCult.ItemEnchant.ClockworkItemEnchantSystem>();
            var noMind = em.SpawnEntity("MobHuman", coords);
            em.EnsureComponent<ClockworkCultistComponent>(noMind);
            server.System<Content.Shared.Mobs.Systems.MobStateSystem>().ChangeMobState(noMind, Content.Shared.Mobs.MobState.Dead);
            Assert.That(enchant.TryReviveCultistAsGolem((shard, em.GetComponent<ClockworkShardComponent>(shard)), noMind, user), Is.False);
            Assert.That(enchant.TryReviveCultistAsGolem((shard, em.GetComponent<ClockworkShardComponent>(shard)), corpse, user), Is.True);
            var golem = server.System<EntityLookupSystem>().GetEntitiesInRange(coords, 2f)
                .Single(entity => em.HasComponent<ClockworkGolemComponent>(entity));
            createdGolem = golem;
            if (disconnect)
            {
                Assert.That(em.HasComponent<GhostTakeoverAvailableComponent>(golem), Is.True);
                Assert.That(em.GetComponent<GhostRoleComponent>(golem).Taken, Is.False);
                Assert.That(minds.TryGetMind(golem, out _, out _), Is.False);
            }
            else
            {
                Assert.That(player.AttachedEntity, Is.EqualTo(golem));
                Assert.That(em.GetComponent<MindComponent>(mind).OwnedEntity, Is.EqualTo(golem));
                Assert.That(em.HasComponent<GhostRoleComponent>(golem), Is.False);
            }
            foreach (var item in new[] { held, backpack })
                Assert.That(em.GetComponent<TransformComponent>(item).ParentUid, Is.Not.EqualTo(corpse));
            Assert.That(em.IsQueuedForDeletion(corpse), Is.True);
            Assert.That(em.IsQueuedForDeletion(shard), Is.True);
        });
        if (disconnect)
        {
            var replacement = await server.AddDummySession("golem_replacement");
            await server.WaitAssertion(() =>
            {
                var role = em.GetComponent<GhostRoleComponent>(createdGolem);
                Assert.That(server.System<GhostRoleSystem>().Takeover(replacement, role.Identifier), Is.True);
                Assert.That(replacement.AttachedEntity, Is.EqualTo(createdGolem));
                Assert.That(minds.TryGetMind(createdGolem, out var replacementMind, out _), Is.True);
                Assert.That(server.System<Content.Shared.Roles.SharedRoleSystem>()
                    .MindHasRole<ClockworkCultistRoleComponent>(replacementMind), Is.True);
                Assert.That(role.Taken, Is.True);
            });
        }
        await pair.RunTicksSync(5);
        await server.WaitAssertion(() =>
        {
            Assert.That(em.Deleted(held), Is.False);
            Assert.That(em.Deleted(backpack), Is.False);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task GolemHumanoidDamageAndEquipmentContract()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var coords = (await pair.CreateTestMap()).GridCoords;
        await server.WaitAssertion(() =>
        {
            var golem = em.SpawnEntity("SunriseMobClockworkGolem", coords);
            Assert.That(em.HasComponent<Content.Shared.Body.BodyComponent>(golem), Is.True);
            Assert.That(em.HasComponent<Content.Shared.Damage.Components.DamageExaminableComponent>(golem), Is.True);
            var inventory = em.GetComponent<InventoryComponent>(golem);
            Assert.That(inventory.Slots.Select(slot => slot.Name), Is.EquivalentTo(new[] { "pocket1", "pocket2", "belt", "back", "ears", "id" }));
            var gun = em.SpawnEntity("WeaponPistolMk58", coords);
            var shot = new Content.Shared.Weapons.Ranged.Events.ShotAttemptedEvent
            {
                User = golem,
                Used = (gun, em.GetComponent<Content.Shared.Weapons.Ranged.Components.GunComponent>(gun))
            };
            em.EventBus.RaiseLocalEvent(golem, ref shot);
            Assert.That(shot.Cancelled, Is.True);
            var damage = server.System<DamageableSystem>();
            damage.TryChangeDamage(golem, new DamageSpecifier { DamageDict = { ["Blunt"] = 20, ["Heat"] = 20, ["Shock"] = 20 } }, ignoreVariance: true, ignoreGlobalModifiers: true);
            var taken = damage.GetPositiveDamage((golem, em.GetComponent<DamageableComponent>(golem))).DamageDict;
            Assert.That(taken["Blunt"].Float(), Is.EqualTo(9f).Within(0.01f));
            Assert.That(taken["Heat"].Float(), Is.EqualTo(9f).Within(0.01f));
            var health = em.GetComponent<Content.Shared.HealthExaminable.HealthExaminableComponent>(golem);
            Assert.That(server.System<Content.Shared.HealthExaminable.HealthExaminableSystem>()
                .CreateMarkup(golem, health, em.GetComponent<DamageableComponent>(golem)).IsEmpty, Is.False);
            var outsider = em.SpawnEntity("MobHuman", coords);
            var brass = em.SpawnEntity("SheetBrass", coords);
            var repairAttempt = new Content.Shared.Interaction.AfterInteractEvent(outsider, brass, golem, coords, true);
            em.EventBus.RaiseLocalEvent(brass, repairAttempt);
            Assert.That(repairAttempt.Handled, Is.False);
            var inventorySystem = server.System<InventorySystem>();
            foreach (var (item, slot) in new[] {
                ("ClothingOuterArmorBasic", "outerClothing"), ("ClothingUniformJumpsuitColorGrey", "jumpsuit"),
                ("ClothingHeadHelmetBasic", "head"), ("ClothingMaskGas", "mask"),
                ("ClothingEyesGlasses", "eyes"), ("ClothingHandsGlovesColorBlack", "gloves"),
                ("ClothingShoesColorBlack", "shoes") })
            {
                var clothing = em.SpawnEntity(item, coords);
                Assert.That(inventorySystem.TryEquip(golem, clothing, slot), Is.False, slot);
            }
            foreach (var (item, slot) in new[] { ("ClothingBeltUtility", "belt"), ("ClothingBackpack", "back"),
                ("ClothingHeadsetGrey", "ears"), ("Crowbar", "pocket1"), ("Screwdriver", "pocket2") })
            {
                var equipment = em.SpawnEntity(item, coords);
                Assert.That(inventorySystem.TryEquip(golem, equipment, slot), Is.True, slot);
            }
            Assert.That((taken.TryGetValue("Shock", out var shock) ? shock.Float() : 0f), Is.Zero);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task CogscarabPickupRequiresCultistAndPreservesPilotAndModules()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var hands = server.System<SharedHandsSystem>();
        var interaction = server.System<SharedInteractionSystem>();
        var minds = server.System<SharedMindSystem>();
        var coords = (await pair.CreateTestMap()).GridCoords;
        var player = pair.Player!;

        EntityUid scarab = default;
        EntityUid cultist = default;
        EntityUid mind = default;
        EntityUid[] modules = [];
        await server.WaitAssertion(() =>
        {
            scarab = entMan.SpawnEntity("SunriseMobCogscarab", coords);
            var nonCultist = entMan.SpawnEntity("MobHuman", coords);
            cultist = entMan.SpawnEntity("MobHuman", coords);
            Assert.That(server.System<ClockworkCultistSystem>().TryConvertCultist(cultist, giveConversionItem: false), Is.True);
            (mind, var mindComp) = minds.CreateMind(player.UserId, "Scarab pilot");
            minds.TransferTo(mind, scarab, ghostCheckOverride: true, mind: mindComp);
            modules = entMan.GetComponent<BorgChassisComponent>(scarab).ModuleContainer.ContainedEntities.ToArray();
            entMan.GetComponent<CogscarabComponent>(scarab).WindUpSeconds = 100f;

            Assert.That(server.System<ActionBlockerSystem>().CanPickup(nonCultist, scarab), Is.False);
            interaction.InteractHand(nonCultist, scarab);
            Assert.That(hands.IsHolding(nonCultist, scarab), Is.False);
            Assert.That(hands.TryPickupAnyHand(nonCultist, scarab, checkActionBlocker: false), Is.False);

            interaction.InteractHand(cultist, scarab);
            Assert.That(hands.IsHolding(cultist, scarab), Is.True);
        });

        await pair.RunTicksSync(10);
        await server.WaitAssertion(() =>
        {
            Assert.That(player.AttachedEntity, Is.EqualTo(scarab));
            Assert.That(minds.TryGetMind(scarab, out var carriedMind, out _), Is.True);
            Assert.That(carriedMind, Is.EqualTo(mind));
            var chassis = entMan.GetComponent<BorgChassisComponent>(scarab);
            Assert.That(chassis.Active, Is.True);
            Assert.That(chassis.ModuleContainer.ContainedEntities, Is.EqualTo(modules));
            foreach (var module in modules)
                Assert.That(entMan.GetComponent<BorgModuleComponent>(module).Installed, Is.True);
            Assert.That(hands.TryDrop(cultist, scarab), Is.True);
        });

        await pair.RunTicksSync(10);
        await server.WaitAssertion(() =>
        {
            Assert.That(hands.IsHolding(cultist, scarab), Is.False);
            Assert.That(player.AttachedEntity, Is.EqualTo(scarab));
            Assert.That(minds.TryGetMind(scarab, out var droppedMind, out _), Is.True);
            Assert.That(droppedMind, Is.EqualTo(mind));
            var chassis = entMan.GetComponent<BorgChassisComponent>(scarab);
            Assert.That(chassis.Active, Is.True);
            Assert.That(chassis.ModuleContainer.ContainedEntities, Is.EqualTo(modules));
            foreach (var module in modules)
                Assert.That(entMan.GetComponent<BorgModuleComponent>(module).Installed, Is.True);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task CogscarabRejectsEmpEffects()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var coords = (await pair.CreateTestMap()).GridCoords;

        await server.WaitAssertion(() =>
        {
            var scarab = entMan.SpawnEntity("SunriseMobCogscarab", coords);
            // Батарея гарантирует наблюдаемый эффект, если ЭМИ проходит проверку иммунитета.
            entMan.AddComponent<BatteryComponent>(scarab);
            var emp = server.System<SharedEmpSystem>();
            var duration = TimeSpan.FromSeconds(3);
            Assert.That(emp.TryEmpEffects(scarab, 50f, duration), Is.False);
            entMan.RemoveComponent<EmpImmuneComponent>(scarab);
            Assert.That(emp.TryEmpEffects(scarab, 50f, duration), Is.True);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task CogscarabOptionAModulesWindUpAndFabricatorSlotTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var damageSys = server.System<DamageableSystem>();
        var mindSys = server.System<SharedMindSystem>();
        var alertsSys = server.System<AlertsSystem>();
        var protoMan = server.ProtoMan;

        var mapData = await pair.CreateTestMap();
        var coords = mapData.GridCoords;

        EntityUid scarab = default;
        EntityUid beacon = default;
        EntityUid fabricator = default;
        EntityUid shell = default;

        await server.WaitAssertion(() =>
        {
            scarab = entMan.SpawnEntity("SunriseMobCogscarab", coords);

            // Облегчённое BorgChassis без батареи, панели проводов и законов
            Assert.That(entMan.TryGetComponent<BorgChassisComponent>(scarab, out var chassis), Is.True);
            Assert.That(chassis!.MaxModules, Is.EqualTo(3));
            Assert.That(chassis.ModuleContainer.ContainedEntities.Count, Is.EqualTo(3));
            Assert.That(entMan.HasComponent<InventoryComponent>(scarab), Is.True);
            Assert.That(entMan.HasComponent<VentCrawlerComponent>(scarab), Is.True);
            Assert.That(entMan.HasComponent<FlashImmunityComponent>(scarab), Is.True);

            Assert.That(entMan.HasComponent<PowerCellSlotComponent>(scarab), Is.False);
            Assert.That(entMan.HasComponent<PowerCellDrawComponent>(scarab), Is.False);
            Assert.That(entMan.HasComponent<WiresPanelComponent>(scarab), Is.False);
            Assert.That(entMan.HasComponent<SiliconLawProviderComponent>(scarab), Is.False);

            // Вселение Mind активирует шасси и все 3 модуля SunriseBorgModuleClockwork*, без выдачи PrepareMagicAction
            var (mindId, _) = mindSys.CreateMind(null, "Scarab Mind");
            mindSys.TransferTo(mindId, scarab, ghostCheckOverride: true);
            Assert.That(chassis.Active, Is.True);
            Assert.That(entMan.GetComponent<ClockworkCultistComponent>(scarab).PrepareMagicAction, Is.Null);
            foreach (var mod in chassis.ModuleContainer.ContainedEntities)
            {
                Assert.That(entMan.GetComponent<BorgModuleComponent>(mod).Installed, Is.True);
            }

            var scarabComp = entMan.GetComponent<CogscarabComponent>(scarab);
            Assert.That(scarabComp.MaxWindUpSeconds, Is.EqualTo(150f).Within(0.01f));
            Assert.That(scarabComp.WindUpSeconds, Is.EqualTo(150f).Within(0.01f));

            // Неинвертированный HUD-алерт: 150 с = severity 1
            var alertKey = protoMan.Index(WindUpAlertId).AlertKey;
            Assert.That(alertsSys.TryGetAlertState(scarab, alertKey, out var alertFull), Is.True);
            Assert.That(alertFull.Severity, Is.EqualTo(1));

            // Слот Фабрикатора освобождается при QueueDel оболочки и при QueueDel скарабея
            fabricator = entMan.SpawnEntity("SunriseCogscarabFabricator", coords.Offset(new Vector2(2f, 0f)));
            var fabComp = entMan.GetComponent<CogscarabFabricatorComponent>(fabricator);
            shell = entMan.SpawnEntity("SunriseCogscarabShell", coords.Offset(new Vector2(2f, 0f)));
            entMan.GetComponent<CogscarabShellComponent>(shell).Fabricator = fabricator;
            fabComp.ProducedEntities.Add(shell);
            entMan.QueueDeleteEntity(shell);

            scarabComp.Fabricator = fabricator;
            fabComp.ProducedEntities.Add(scarab);
        });

        await pair.RunTicksSync(2);

        await server.WaitAssertion(() =>
        {
            var fabComp = entMan.GetComponent<CogscarabFabricatorComponent>(fabricator);
            Assert.That(fabComp.ProducedEntities.Contains(shell), Is.False);
        });

        // Вдали от Маяка завод снижается на ~1 с/с
        await pair.RunSeconds(2.5f);

        await server.WaitAssertion(() =>
        {
            var scarabComp = entMan.GetComponent<CogscarabComponent>(scarab);
            Assert.That(scarabComp.WindUpSeconds, Is.LessThan(150f));

            // При 0 с наносится 2 Blunt/с и алерт становится severity 6
            scarabComp.WindUpSeconds = 0f;
            entMan.Dirty(scarab, scarabComp);
        });

        await pair.RunSeconds(2.2f);

        await server.WaitAssertion(() =>
        {
            var alertKey = protoMan.Index(WindUpAlertId).AlertKey;
            Assert.That(alertsSys.TryGetAlertState(scarab, alertKey, out var alertEmpty), Is.True);
            Assert.That(alertEmpty.Severity, Is.EqualTo(6));
            Assert.That(damageSys.GetPositiveDamage((scarab, entMan.GetComponent<DamageableComponent>(scarab))).GetTotal().Float(), Is.GreaterThanOrEqualTo(2f));

            // Рядом с активным Маяком подзарядка +10 с/с
            ClockworkWave4AMechanicsTest.AddStationArea(entMan, mapData.Grid);
            beacon = entMan.SpawnEntity("SunriseHeraldsBeacon", coords);
            var xform = entMan.GetComponent<TransformComponent>(beacon);
            if (!xform.Anchored)
                server.System<SharedTransformSystem>().AnchorEntity(beacon, xform);
        });

        await pair.RunSeconds(2.2f);

        await server.WaitAssertion(() =>
        {
            var scarabComp = entMan.GetComponent<CogscarabComponent>(scarab);
            Assert.That(scarabComp.WindUpSeconds, Is.GreaterThanOrEqualTo(10f));

            // При 35 урона (Dead) скарабей удаляется и освобождает слот Фабрикатора
            damageSys.TryChangeDamage(scarab, new DamageSpecifier { DamageDict = { ["Blunt"] = 50 } }, ignoreResistances: true, ignoreVariance: true);
        });

        await pair.RunTicksSync(2);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.Deleted(scarab), Is.True);
            var fabComp = entMan.GetComponent<CogscarabFabricatorComponent>(fabricator);
            Assert.That(fabComp.ProducedEntities.Contains(scarab), Is.False);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task BrassmakerAndGolemHandsTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var cultistSys = server.System<ClockworkCultistSystem>();
        var damageSys = server.System<DamageableSystem>();
        var stackSys = server.System<SharedStackSystem>();
        var handsSys = server.System<SharedHandsSystem>();
        var mindSys = server.System<SharedMindSystem>();
        var interactSys = server.System<SharedInteractionSystem>();
        var lookupSys = server.System<EntityLookupSystem>();

        var mapData = await pair.CreateTestMap();
        var coords = mapData.GridCoords;

        EntityUid cultist = default;
        EntityUid brassmaker = default;
        EntityUid steel = default;
        EntityUid canister = default;
        EntityUid heldSteel = default;
        EntityUid existingBrass = default;
        EntityUid golem = default;
        EntityUid brass = default;
        EntityUid golemMind = default;
        EntityUid backpack = default;
        EntityUid pocketItem = default;

        await server.WaitAssertion(() =>
        {
            cultist = entMan.SpawnEntity("MobHuman", coords);
            Assert.That(cultistSys.TryConvertCultist(cultist, giveConversionItem: false), Is.True);

            brassmaker = entMan.SpawnEntity("SunriseBrassmaker", coords);
            Assert.That(handsSys.TryPickupAnyHand(cultist, brassmaker), Is.True);

            // Отказ на канистре (нет ItemComponent) и на предмете в руках/контейнере
            canister = entMan.SpawnEntity("AirCanister", coords.Offset(new Vector2(0.2f, 0.2f)));
            Assert.That(interactSys.InteractUsing(cultist, brassmaker, canister, entMan.GetComponent<TransformComponent>(canister).Coordinates, checkCanInteract: false), Is.False);

            heldSteel = entMan.SpawnEntity("SheetSteel1", coords);
            handsSys.TryPickupAnyHand(cultist, heldSteel);
            Assert.That(interactSys.InteractUsing(cultist, brassmaker, heldSteel, entMan.GetComponent<TransformComponent>(heldSteel).Coordinates, checkCanInteract: false), Is.False);
            handsSys.TryDrop(cultist, heldSteel, checkActionBlocker: false);

            // Держим уже 29 листов латуни в другой руке -> при выплавке 2 листов стек дополняется до 30 и 1 лишний спавнится отдельно
            existingBrass = entMan.SpawnEntity("SheetBrass1", coords);
            stackSys.SetCount((existingBrass, null), 29);
            Assert.That(handsSys.TryPickupAnyHand(cultist, existingBrass), Is.True);

            // 9 листов стали * 100 = 900 стали -> 2 листа латуни + 100 остаток
            steel = entMan.SpawnEntity("SheetSteel1", coords.Offset(new Vector2(0.2f, 0f)));
            stackSys.SetCount((steel, null), 9);

            Assert.That(interactSys.InteractUsing(cultist, brassmaker, steel, entMan.GetComponent<TransformComponent>(steel).Coordinates, checkCanInteract: false), Is.True);
            Assert.That(interactSys.UseInHandInteraction(cultist, brassmaker, checkCanInteract: false), Is.True);

            var bmComp = entMan.GetComponent<ClockworkBrassmakerComponent>(brassmaker);
            Assert.That(bmComp.StoredSteel, Is.EqualTo(100));
            Assert.That(entMan.GetComponent<StackComponent>(existingBrass).Count, Is.EqualTo(30));

            // Голем: реальные стартовые руки, ComplexInteraction, Blunt 14, без Reflect, саморемонт своими руками и сохранность Mind при смерти
            golem = entMan.SpawnEntity("SunriseMobClockworkGolem", coords.Offset(new Vector2(1f, 0f)));
            Assert.That(entMan.HasComponent<ReflectComponent>(golem), Is.False);
            Assert.That(entMan.HasComponent<ClockworkGolemComponent>(golem), Is.True);
            Assert.That(handsSys.EnumerateHands(golem).Count(), Is.GreaterThanOrEqualTo(2));

            var (mindId, _) = mindSys.CreateMind(null, "Golem Mind");
            golemMind = mindId;
            mindSys.TransferTo(mindId, golem, ghostCheckOverride: true);

            var melee = entMan.GetComponent<MeleeWeaponComponent>(golem);
            Assert.That(melee.Damage.DamageDict["Blunt"].Float(), Is.EqualTo(14f).Within(0.01f));

            damageSys.TryChangeDamage(golem, new DamageSpecifier { DamageDict = { ["Blunt"] = 45, ["Heat"] = 45 } }, ignoreResistances: true, ignoreVariance: true, ignoreGlobalModifiers: true);
            backpack = entMan.SpawnEntity("ClothingBackpack", coords);
            pocketItem = entMan.SpawnEntity("Crowbar", coords);
            var inventory = server.System<InventorySystem>();
            Assert.That(inventory.TryEquip(golem, backpack, "back"), Is.True);
            Assert.That(inventory.TryEquip(golem, pocketItem, "pocket1"), Is.True);

            brass = entMan.SpawnEntity("SheetBrass1", coords);
            stackSys.SetCount((brass, null), 5);
            Assert.That(handsSys.TryPickupAnyHand(golem, brass), Is.True);

            Assert.That(interactSys.InteractUsing(golem, brass, golem, entMan.GetComponent<TransformComponent>(golem).Coordinates, checkCanInteract: false), Is.True);
        });

        await pair.RunSeconds(1.5f);

        await server.WaitAssertion(() =>
        {
            var brassStack = entMan.GetComponent<StackComponent>(brass);
            Assert.That(brassStack.Count, Is.EqualTo(3));
            var repaired = damageSys.GetPositiveDamage((golem, entMan.GetComponent<DamageableComponent>(golem))).DamageDict;
            Assert.That(repaired["Blunt"].Float(), Is.LessThan(45f));
            Assert.That(repaired["Heat"].Float(), Is.LessThan(45f));

            // Смерть сбрасывает латунь на пол, спавнит SunriseClockworkGolemRemains и сохраняет Mind
            damageSys.TryChangeDamage(golem, new DamageSpecifier { DamageDict = { ["Blunt"] = 400 } }, ignoreResistances: true, ignoreVariance: true);
        });

        await pair.RunTicksSync(2);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.Deleted(golem), Is.True);
            Assert.That(entMan.Deleted(golemMind), Is.False);
            Assert.That(entMan.Deleted(brass), Is.False);
            foreach (var item in new[] { brass, backpack, pocketItem })
            {
                Assert.That(entMan.Deleted(item), Is.False);
                Assert.That(entMan.GetComponent<TransformComponent>(item).ParentUid, Is.Not.EqualTo(golem));
            }

            var foundRemains = false;
            foreach (var ent in lookupSys.GetEntitiesInRange(coords, 1.5f))
            {
                if (entMan.GetComponent<MetaDataComponent>(ent).EntityPrototype?.ID == "SunriseClockworkGolemRemains")
                {
                    foundRemains = true;
                    break;
                }
            }
            Assert.That(foundRemains, Is.True);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task WallGearFalseWallAndDecalCleanupTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var cultistSys = server.System<ClockworkCultistSystem>();
        var xformSys = server.System<SharedTransformSystem>();
        var examineSys = server.System<ExamineSystemShared>();
        var decalSys = server.System<DecalSystem>();
        var mapSys = server.System<SharedMapSystem>();
        var tileDefMan = server.ResolveDependency<ITileDefinitionManager>();
        var interactSys = server.System<SharedInteractionSystem>();
        var lookupSys = server.System<EntityLookupSystem>();

        var mapData = await pair.CreateTestMap();
        var coords = mapData.GridCoords;

        EntityUid cultist = default;
        EntityUid nonCultist = default;
        EntityUid gear = default;
        EntityUid screwdriver = default;
        EntityUid falseWall = default;
        EntityUid solidFalseWall = default;

        await server.WaitAssertion(() =>
        {
            var gridUid = mapData.Grid.Owner;
            var gridComp = entMan.GetComponent<MapGridComponent>(gridUid);
            var platingDef = (ContentTileDefinition) tileDefMan["Plating"];
            mapSys.SetTile(gridUid, gridComp, new Vector2i(-2, 0), new Tile(platingDef.TileId));
            mapSys.SetTile(gridUid, gridComp, new Vector2i(-1, 0), new Tile(platingDef.TileId));
            mapSys.SetTile(gridUid, gridComp, new Vector2i(1, 0), new Tile(platingDef.TileId));

            cultist = entMan.SpawnEntity("MobHuman", coords);
            Assert.That(cultistSys.TryConvertCultist(cultist, giveConversionItem: false), Is.True);
            nonCultist = entMan.SpawnEntity("MobHuman", coords.Offset(new Vector2(0.5f, 0f)));

            // 1. Открученная SunriseWallGear разбирается отвёрткой в SheetBrass1
            gear = entMan.SpawnEntity("SunriseWallGear", coords.Offset(new Vector2(1f, 0f)));
            xformSys.Unanchor(gear, entMan.GetComponent<TransformComponent>(gear));
            screwdriver = entMan.SpawnEntity("Screwdriver", coords);
            Assert.That(interactSys.InteractUsing(cultist, screwdriver, gear, entMan.GetComponent<TransformComponent>(gear).Coordinates, checkCanInteract: false), Is.True);

            // 2. Фальшивая стена закреплена и не выдаёт себя не-культисту при осмотре
            falseWall = entMan.SpawnEntity("WallClockFalse", coords.Offset(new Vector2(-1f, 0f)));
            solidFalseWall = entMan.SpawnEntity("SunriseWallSolidFalse", coords.Offset(new Vector2(-2f, 0f)));
            Assert.That(entMan.GetComponent<TransformComponent>(falseWall).Anchored, Is.True);
            Assert.That(entMan.GetComponent<TransformComponent>(solidFalseWall).Anchored, Is.True);

            var unanchoredText = Loc.GetString("examinable-unanchored", ("target", falseWall));
            var hintText = Loc.GetString("clockwork-false-wall-examined");

            var nonCultExamine = examineSys.GetExamineText(falseWall, nonCultist).ToMarkup();
            Assert.That(nonCultExamine, Does.Not.Contain(unanchoredText));
            Assert.That(nonCultExamine, Does.Not.Contain(hintText));

            var solidUnanchoredText = Loc.GetString("examinable-unanchored", ("target", solidFalseWall));
            var solidExamine = examineSys.GetExamineText(solidFalseWall, nonCultist).ToMarkup();
            Assert.That(solidExamine, Does.Not.Contain(solidUnanchoredText));

            var cultExamine = examineSys.GetExamineText(falseWall, cultist).ToMarkup();
            Assert.That(cultExamine, Does.Contain(hintText));

            // 3. Ручная укладка латуни сохраняет декаль; конверсия очищает её.
            var tileIdx = mapSys.CoordinatesToTile(gridUid, gridComp, coords);
            var decalCoords = new EntityCoordinates(gridUid, tileIdx.X + 0.5f, tileIdx.Y + 0.5f);
            Assert.That(decalSys.TryAddDecal("BrickTileDarkBox", decalCoords, out _), Is.True);
            Assert.That(decalSys.GetDecalsIntersecting(gridUid, new Box2(tileIdx.X, tileIdx.Y, tileIdx.X + 1, tileIdx.Y + 1)).Count, Is.GreaterThan(0));

            var brassDef = (ContentTileDefinition)tileDefMan["FloorBrass"];
            mapSys.SetTile(gridUid, gridComp, tileIdx, new Tile(brassDef.TileId));
            Assert.That(decalSys.GetDecalsIntersecting(gridUid, new Box2(tileIdx.X, tileIdx.Y, tileIdx.X + 1, tileIdx.Y + 1)).Count, Is.GreaterThan(0));
            var steelDef = (ContentTileDefinition)tileDefMan["FloorSteel"];
            mapSys.SetTile(gridUid, gridComp, tileIdx, new Tile(steelDef.TileId));
            server.System<WorldConversionSystem>().TryConvertNeighborFloor(coords, "ClockworkWorldConversion", radius: 0);
            Assert.That(decalSys.GetDecalsIntersecting(gridUid, new Box2(tileIdx.X, tileIdx.Y, tileIdx.X + 1, tileIdx.Y + 1)).Count, Is.EqualTo(0));
        });

        await pair.RunSeconds(2.5f);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.Deleted(gear), Is.True);
            var foundBrass = false;
            foreach (var ent in lookupSys.GetEntitiesInRange(coords, 1.5f))
            {
                if (entMan.GetComponent<MetaDataComponent>(ent).EntityPrototype?.ID == "SheetBrass1")
                {
                    foundBrass = true;
                    break;
                }
            }
            Assert.That(foundBrass, Is.True);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task CogscarabShellActivationFromHandTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, DummyTicker = false });
        var server = pair.Server;
        var entMan = server.EntMan;
        var cultistSys = server.System<ClockworkCultistSystem>();
        var handsSys = server.System<SharedHandsSystem>();
        var interactSys = server.System<SharedInteractionSystem>();
        var ghostRoleSys = server.System<GhostRoleSystem>();
        var containerSys = server.System<SharedContainerSystem>();
        var mindSys = server.System<SharedMindSystem>();
        var playerMan = server.ResolveDependency<IPlayerManager>();

        var mapData = await pair.CreateTestMap();
        var coords = mapData.GridCoords;

        await server.WaitAssertion(() =>
        {
            var cultist = entMan.SpawnEntity("MobHuman", coords);
            Assert.That(cultistSys.TryConvertCultist(cultist, giveConversionItem: false), Is.True);

            var shell = entMan.SpawnEntity("SunriseCogscarabShell", coords);
            Assert.That(handsSys.TryPickupAnyHand(cultist, shell), Is.True);
            Assert.That(interactSys.UseInHandInteraction(cultist, shell, checkCanInteract: false), Is.True);
            Assert.That(entMan.TryGetComponent<GhostRoleComponent>(shell, out var ghostRole), Is.True);

            var playerSession = playerMan.Sessions.First();
            Assert.That(ghostRoleSys.Takeover(playerSession, ghostRole!.Identifier), Is.True);

            var mindId = mindSys.GetMind(playerSession.UserId);
            Assert.That(mindId, Is.Not.Null);

            var scarab = entMan.GetComponent<MindComponent>(mindId!.Value).OwnedEntity;
            Assert.That(scarab, Is.Not.Null);
            Assert.That(entMan.GetComponent<MetaDataComponent>(scarab!.Value).EntityPrototype?.ID, Is.EqualTo("SunriseMobCogscarab"));
            Assert.That(containerSys.IsEntityInContainer(scarab.Value), Is.False);
            Assert.That(entMan.GetComponent<TransformComponent>(scarab.Value).ParentUid, Is.EqualTo(mapData.Grid.Owner));
        });

        await pair.CleanReturnAsync();
    }
}
