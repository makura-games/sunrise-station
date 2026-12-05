using System.Numerics;
using System.Linq;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.IntegrationTests.Tests.Interaction;
using Content.Server._Sunrise.Antags.Abductor;
using Content.Shared._Sunrise.Antags.Abductor;
using Content.Shared.Actions.Components;
using Content.Shared.Actions;
using Content.Shared.Eye;
using Content.Shared.Interaction;
using Content.Shared.Interaction.Events;
using Content.Shared.UserInterface;
using Content.Shared.Inventory;
using Content.Shared.Hands.Components;
using Content.Shared.Damage;
using Content.Shared.Damage.Systems;
using Content.Shared.Damage.Components;
using Content.Shared.Stunnable;
using Content.Shared.Starlight.ItemSwitch;
using Content.Shared.Strip.Components;
using Content.Shared.Cuffs.Components;
using Content.Shared.Clothing.Components;
using Content.Shared.Nutrition.Components;
using Content.Shared.Pinpointer;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Audio;
using Robust.Client.GameObjects;
using Content.Client.Inventory;
using AbductorGizmoDisguiseBui = Content.Client._Sunrise.Antags.Abductor.AbductorGizmoDisguiseBui;
using Content.Client._Sunrise.UserInterface.Radial;
using System.Reflection;
using Robust.Client.UserInterface.Controls;

namespace Content.IntegrationTests.Tests._Sunrise.Abductor;

[TestFixture]
public sealed class AbductorGizmoScanTest : InteractionTest
{
    private static readonly EntProtoId GizmoPrototype = "AbductorGizmo";
    private static readonly EntProtoId ConsolePrototype = "AbductorHumanObservationConsole";
    private static readonly EntProtoId UniformPrototype = "ClothingUniformJumpsuitAbductor";
    private static readonly EntProtoId AgentVestPrototype = "ClothingOuterArmorAbductor";
    [SidedDependency(Side.Server)] private readonly AbductorSystem _abductor = default!;
    [SidedDependency(Side.Server)] private readonly InventorySystem _inventory = default!;
    [SidedDependency(Side.Server)] private readonly SharedItemSwitchSystem _switch = default!;
    [SidedDependency(Side.Server)] private readonly Robust.Server.GameObjects.UserInterfaceSystem _ui = default!;
    protected override string PlayerPrototype => "MobAbductorScientist";

    [Test]
    public async Task RadialMenuKeepsUnreceivedAppearanceIdentifiers()
    {
        await Client.WaitPost(() =>
        {
            var ids = Enumerable.Range(1, 5).Select(i => new NetEntity(500000 + i)).ToArray();
            var bui = new AbductorGizmoDisguiseBui(CEntMan.GetEntity(Player), AbductorGizmoUiKey.Disguises);
            var flags = BindingFlags.Instance | BindingFlags.NonPublic;
            typeof(AbductorGizmoDisguiseBui).GetMethod("Open", flags)!.Invoke(bui, null);
            var state = new AbductorGizmoDisguisesState(ids.Select(id => new AbductorAppearanceEntry(id, "appearance")).ToList(), null);
            typeof(AbductorGizmoDisguiseBui).GetMethod("UpdateState", flags)!.Invoke(bui, [state]);
            var menu = (RadialContainer) typeof(AbductorGizmoDisguiseBui).GetField("_menu", flags)!.GetValue(bui)!;
            var views = menu.Layout.Children.Cast<RadialButton>()
                .SelectMany(button => button.Controller.Children).OfType<SpriteView>().ToArray();
            Assert.That(views, Has.Length.EqualTo(5));
            Assert.That(views.Select(view => view.NetEnt), Is.EquivalentTo(ids.Select(id => (NetEntity?) id)));
            Assert.That(views.All(view => view.Entity == null), Is.True);
            bui.Dispose();
        });
    }

    [Test]
    public async Task ProjectionClothingInheritsChameleonPartsAndGlassSounds()
    {
        await Server.WaitPost(() =>
        {
            var coords = SEntMan.GetComponent<TransformComponent>(SPlayer).Coordinates;
            foreach (var slot in new[] { "Back", "Belt", "Ears", "Eyes", "Gloves", "Head", "Mask", "Neck", "Inner", "Outer", "Feet", "SuitStorage" })
            {
                var item = SSpawnAtPosition($"AbductorProjectionClothing{slot}", coords);
                var clothing = SEntMan.GetComponent<FleetingClothingComponent>(item);
                Assert.That(clothing.RemovedSound, Is.TypeOf<SoundCollectionSpecifier>());
                Assert.That(((SoundCollectionSpecifier) clothing.RemovedSound!).Collection?.Id, Is.EqualTo("GlassBreak"));
                Assert.That(clothing.RemovedPopup?.ToString(), Is.EqualTo("abductor-projection-clothing-removed"));
                Assert.That(SEntMan.HasComponent<ChameleonClothingComponent>(item), Is.True);
                Assert.That(SEntMan.GetComponent<ClothingComponent>(item).Slots, Is.Not.EqualTo(SlotFlags.NONE));
                Assert.That(SEntMan.GetComponent<FlavorProfileComponent>(item).Flavors, Is.Empty);
            }
        });
    }

    [Test]
    public async Task EyeScansWithHeldGizmoAndKeepsAiEyesSeparate()
    {
        var item = await PlaceInHands(GizmoPrototype);
        var scanner = ToServer(item);
        await Server.WaitPost(() =>
        {
            var coords = SEntMan.GetComponent<TransformComponent>(SPlayer).Coordinates;
            var armorConsole = SSpawnAtPosition("AbductorConsole", coords);
            SSpawnAtPosition("MobAbductorAgent", coords);
            SEntMan.EventBus.RaiseLocalEvent(armorConsole, new BeforeActivatableUIOpenEvent(SPlayer));
            var mapSystem = SEntMan.System<SharedMapSystem>();
            var remoteMap = mapSystem.CreateMap(out var remoteMapId);
            var target = SSpawnAtPosition("MobHuman", new EntityCoordinates(remoteMap, Vector2.Zero));
            var camera = SSpawnAtPosition(ConsolePrototype, coords);
            SEntMan.EventBus.RaiseLocalEvent(camera, new BeforeActivatableUIOpenEvent(SPlayer));
            var beacon = new SharedNavMapSystem.NavMapBeacon(SEntMan.GetNetEntity(target), Color.White, "", Vector2.Zero);
            SEntMan.EventBus.RaiseLocalEvent(camera, new AbductorBeaconChosenBuiMsg
            {
                Actor = SPlayer,
                UiKey = AbductorCameraConsoleUIKey.Key,
                Beacon = beacon,
            });

            var eyeNet = SEntMan.GetComponent<AbductorHumanObservationConsoleComponent>(camera).RemoteEntity;
            Assert.That(eyeNet, Is.Not.Null);
            var eye = SEntMan.GetEntity(eyeNet!.Value);
            var aiEye = SSpawnAtPosition("StationAiHolo", coords);
            var aiBrain = SSpawnAtPosition("StationAiBrain", coords);
            var viewerMask = SEntMan.GetComponent<EyeComponent>(SPlayer).VisibilityMask;
            var aiMask = SEntMan.GetComponent<EyeComponent>(aiBrain).VisibilityMask;
            var eyeLayer = SEntMan.GetComponent<MetaDataComponent>(eye).VisibilityMask;
            var aiLayer = SEntMan.GetComponent<MetaDataComponent>(aiEye).VisibilityMask;
            Assert.That(eyeLayer & (int) VisibilityFlags.Abductor, Is.Not.Zero);
            Assert.That(viewerMask & aiLayer, Is.Not.EqualTo(aiLayer));
            Assert.That(aiMask & eyeLayer, Is.Not.EqualTo(eyeLayer));
            Assert.That(EyeComponent.DefaultVisibilityMask & eyeLayer, Is.Not.EqualTo(eyeLayer));
            Assert.That(viewerMask & (int) VisibilityFlags.Subfloor, Is.Zero);

            var abilities = SEntMan.GetComponent<AbductorsAbilitiesComponent>(SPlayer);
            var action = abilities.ScanAppearance!.Value;
            var actions = SEntMan.System<SharedActionsSystem>();
            var targetAction = SEntMan.GetComponent<EntityTargetActionComponent>(action);
            Assert.That(actions.ValidateEntityTarget(SPlayer, target, (action, targetAction)), Is.True);
            var scan = new AbductorGizmoScanActionEvent { Target = target };
            actions.PerformAction(SPlayer, (action, SEntMan.GetComponent<ActionComponent>(action)), scan);
            var gizmo = new Entity<AbductorGizmoComponent>(scanner, SEntMan.GetComponent<AbductorGizmoComponent>(scanner));
            Assert.That(scan.Handled, Is.True);
            Assert.That(_abductor.GetGizmoAppearances(gizmo), Has.Count.EqualTo(1));
            var select = new AbductorSelectAppearanceActionEvent { Performer = SPlayer };
            SEntMan.EventBus.RaiseEvent(EventSource.Local, select);
            Assert.That(select.Handled, Is.True);
            Assert.That(_ui.IsUiOpen(scanner, AbductorGizmoUiKey.Disguises, SPlayer), Is.True);
            SEntMan.DeleteEntity(camera);
            SEntMan.EventBus.RaiseEvent(EventSource.Local, new ExitConsoleEvent { Performer = SPlayer });
            Assert.That(HandSys.IsHolding(SPlayer, scanner), Is.True);
            mapSystem.DeleteMap(remoteMapId);
        });
    }

    [Test]
    public async Task EyeArmorActionIconTracksCurrentVestMode()
    {
        EntityUid action = default;
        EntityUid armor = default;
        EntityUid agent = default;
        EntityUid armorConsole = default;
        await Server.WaitPost(() =>
        {
            var coords = SEntMan.GetComponent<TransformComponent>(SPlayer).Coordinates;
            armorConsole = SSpawnAtPosition("AbductorConsole", coords);
            agent = SSpawnAtPosition("MobAbductorAgent", coords);
            SEntMan.EventBus.RaiseLocalEvent(armorConsole, new BeforeActivatableUIOpenEvent(SPlayer));
            Assert.That(_inventory.TryGetSlotEntity(agent, "outerClothing", out var equipped), Is.True);
            armor = equipped!.Value;
            var target = SSpawnAtPosition("MobHuman", coords);
            var camera = SSpawnAtPosition(ConsolePrototype, coords);
            var beacon = new SharedNavMapSystem.NavMapBeacon(SEntMan.GetNetEntity(target), Color.White, "", Vector2.Zero);
            SEntMan.EventBus.RaiseLocalEvent(camera, new AbductorBeaconChosenBuiMsg
            {
                Actor = SPlayer,
                UiKey = AbductorCameraConsoleUIKey.Key,
                Beacon = beacon,
            });
            var abilities = SEntMan.GetComponent<AbductorsAbilitiesComponent>(SPlayer);
            Assert.That(abilities.SwitchAgentArmor, Is.Not.Null);
            action = abilities.SwitchAgentArmor!.Value;
            Assert.That(SEntMan.GetComponent<ActionComponent>(action).Toggled, Is.False);
        });
        await RunTicksSync(5);
        await Client.WaitPost(() =>
        {
            var sprite = CEntMan.GetComponent<SpriteComponent>(ToClient(action));
            Assert.That(sprite.AllLayers.Any(layer => layer.RsiState.Name == "stealth_mode" && layer.Visible), Is.True);
            Assert.That(sprite.AllLayers.Any(layer => layer.RsiState.Name == "combat_mode" && layer.Visible), Is.False);
        });
        await Server.WaitPost(() =>
        {
            SEntMan.EventBus.RaiseLocalEvent(armorConsole, new AbductorVestModeChangeBuiMsg
            {
                Actor = SPlayer,
                UiKey = AbductorConsoleUIKey.Key,
                Mode = AbductorArmorModeType.Combat,
            });
            Assert.That(SEntMan.GetComponent<ActionComponent>(action).Toggled, Is.True);
        });
        await RunTicksSync(5);
        await Client.WaitPost(() =>
        {
            var sprite = CEntMan.GetComponent<SpriteComponent>(ToClient(action));
            Assert.That(sprite.AllLayers.Any(layer => layer.RsiState.Name == "combat_mode" && layer.Visible), Is.True);
            Assert.That(sprite.AllLayers.Any(layer => layer.RsiState.Name == "stealth_mode" && layer.Visible), Is.False);
        });
        await Server.WaitPost(() =>
        {
            var change = new AbductorSwitchAgentArmorEvent { Performer = SPlayer };
            SEntMan.EventBus.RaiseEvent(EventSource.Local, change);
            Assert.That(change.Handled, Is.True);
            Assert.That(SEntMan.GetComponent<ActionComponent>(action).Toggled, Is.False);
            Assert.That(_inventory.TryUnequip(agent, "outerClothing", force: true), Is.True);
            Assert.That(SEntMan.GetComponent<ActionComponent>(action).Enabled, Is.False);
            Assert.That(_inventory.TryEquip(agent, armor, "outerClothing", force: true), Is.True);
            Assert.That(SEntMan.GetComponent<ActionComponent>(action).Enabled, Is.True);
        });
    }

    [Test]
    public async Task ScanModeAcceptsDistantHumanoid()
    {
        var item = await PlaceInHands(GizmoPrototype);
        var target = await SpawnTarget("MobHuman");
        var serverItem = ToServer(item);
        var serverTarget = ToServer(target);

        await Server.WaitPost(() =>
        {
            var switchMode = new UseInHandEvent(SPlayer);
            SEntMan.EventBus.RaiseLocalEvent(serverItem, switchMode);
            Assert.That(switchMode.Handled, Is.True);

            var coords = SEntMan.GetComponent<TransformComponent>(serverTarget).Coordinates;
            var scan = new AfterInteractEvent(SPlayer, serverItem, serverTarget, coords, false);
            SEntMan.EventBus.RaiseLocalEvent(serverItem, scan);
            Assert.That(scan.Handled, Is.True);
        });
    }

    [Test]
    public async Task ScanningReplacesOldestAppearance()
    {
        var item = await PlaceInHands(GizmoPrototype);
        var serverItem = ToServer(item);

        await Server.WaitPost(() =>
        {
            var component = SEntMan.GetComponent<AbductorGizmoComponent>(serverItem);
            var gizmo = new Entity<AbductorGizmoComponent>(serverItem, component);
            var mode = new UseInHandEvent(SPlayer);
            SEntMan.EventBus.RaiseLocalEvent(serverItem, mode);
            Assert.That(mode.Handled, Is.True);

            var coordinates = SEntMan.GetComponent<TransformComponent>(SPlayer).Coordinates;
            for (var i = 0; i < 6; i++)
            {
                var person = SSpawnAtPosition("MobHuman", coordinates);
                SEntMan.System<MetaDataSystem>().SetEntityName(person, $"Scan {i}");
                Assert.That(_abductor.TryScanAppearance(gizmo, person, SPlayer, false), Is.True);
            }

            var scans = _abductor.GetGizmoAppearances(gizmo);
            Assert.That(scans.Count, Is.EqualTo(5));
            for (var i = 0; i < 5; i++)
                Assert.That(SEntMan.GetComponent<MetaDataComponent>(scans[i]).EntityName, Is.EqualTo($"Scan {i + 1}"));
        });
    }

    [TestCase(false, TestName = "ConsoleFindsScansInInactiveHand")]
    [TestCase(true, TestName = "ConsoleFindsScansInPocket")]
    public async Task ConsoleFindsScansWhenGizmoIsHeldOrInPocket(bool inPocket)
    {
        var item = await PlaceInHands(GizmoPrototype);
        var scanner = ToServer(item);
        await Server.WaitPost(() =>
        {
            var coords = SEntMan.GetComponent<TransformComponent>(SPlayer).Coordinates;
            var console = SSpawnAtPosition("AbductorConsole", coords);
            var agent = SSpawnAtPosition("MobAbductorAgent", coords);
            SEntMan.EventBus.RaiseLocalEvent(scanner, new UseInHandEvent(SPlayer));
            var gizmo = new Entity<AbductorGizmoComponent>(scanner, SEntMan.GetComponent<AbductorGizmoComponent>(scanner));
            for (var i = 0; i < 5; i++)
            {
                var person = SSpawnAtPosition("MobHuman", coords);
                SEntMan.System<MetaDataSystem>().SetEntityName(person, $"Appearance {i}");
                Assert.That(_abductor.TryScanAppearance(gizmo, person, SPlayer, false), Is.True);
            }

            if (inPocket)
            {
                if (!_inventory.TryGetSlotEntity(SPlayer, "jumpsuit", out _))
                    Assert.That(_inventory.TryEquip(SPlayer, SSpawnAtPosition(UniformPrototype, coords), "jumpsuit"), Is.True);
                if (_inventory.TryGetSlotEntity(SPlayer, "pocket2", out _))
                    Assert.That(_inventory.TryUnequip(SPlayer, "pocket2", force: true), Is.True);
                Assert.That(HandSys.TryDrop((SPlayer, Hands)), Is.True);
                Assert.That(_inventory.TryEquip(SPlayer, scanner, "pocket2"), Is.True);
            }
            else
            {
                var hands = HandSys.EnumerateHands((SPlayer, Hands)).ToArray();
                Assert.That(hands, Has.Length.GreaterThanOrEqualTo(2));
                Assert.That(HandSys.SetActiveHand((SPlayer, Hands), hands[1]), Is.True);
            }
            SEntMan.EventBus.RaiseLocalEvent(console, new BeforeActivatableUIOpenEvent(SPlayer));
            Assert.That(_ui.TryGetUiState<AbductorConsoleBuiState>(console, AbductorConsoleUIKey.Key, out var state), Is.True);
            Assert.That(state!.AvailableAppearances, Has.Count.EqualTo(5));
            Assert.That(state.ArmorFound, Is.True);
            var select = new AbductorOpenAppearanceSelectorMessage { Actor = SPlayer, UiKey = AbductorConsoleUIKey.Key };
            SEntMan.EventBus.RaiseLocalEvent(console, select);
            Assert.That(_ui.IsUiOpen(scanner, AbductorGizmoUiKey.Disguises, SPlayer), Is.True);
            var snapshot = _abductor.GetGizmoAppearances(gizmo)[0];
            var selected = new AbductorSelectAppearanceMessage(SEntMan.GetNetEntity(snapshot)) { Actor = SPlayer, UiKey = AbductorGizmoUiKey.Disguises };
            SEntMan.EventBus.RaiseLocalEvent(scanner, selected);
            Assert.That(_inventory.TryGetSlotEntity(agent, "outerClothing", out var armor), Is.True);
            var vest = new Entity<AbductorVestComponent>(armor!.Value, SEntMan.GetComponent<AbductorVestComponent>(armor.Value));
            Assert.That(_abductor.GetVestSelectedAppearance(vest), Is.EqualTo(snapshot));
        });
    }

    [Test]
    public async Task EyeScansUsingGizmoInPocket()
    {
        var item = await PlaceInHands(GizmoPrototype);
        var target = await SpawnTarget("MobHuman");
        var serverItem = ToServer(item);
        var serverTarget = ToServer(target);

        await Server.WaitPost(() =>
        {
            var coords = SEntMan.GetComponent<TransformComponent>(SPlayer).Coordinates;
            if (!_inventory.TryGetSlotEntity(SPlayer, "jumpsuit", out _))
                Assert.That(_inventory.TryEquip(SPlayer, SSpawnAtPosition(UniformPrototype, coords), "jumpsuit"), Is.True);
            if (_inventory.TryGetSlotEntity(SPlayer, "pocket2", out _))
                Assert.That(_inventory.TryUnequip(SPlayer, "pocket2", force: true), Is.True);
            if (_inventory.TryGetSlotEntity(SPlayer, "pocket1", out var pocketItem)
                && SEntMan.HasComponent<AbductorGizmoComponent>(pocketItem))
                Assert.That(_inventory.TryUnequip(SPlayer, "pocket1", force: true), Is.True);

            var mode = new UseInHandEvent(SPlayer);
            SEntMan.EventBus.RaiseLocalEvent(serverItem, mode);
            Assert.That(mode.Handled, Is.True);
            Assert.That(HandSys.TryDrop((SPlayer, Hands)), Is.True);
            Assert.That(_inventory.TryEquip(SPlayer, serverItem, "pocket2"), Is.True);

            var armorConsole = SSpawnAtPosition("AbductorConsole", coords);
            SSpawnAtPosition("MobAbductorAgent", coords);
            SEntMan.EventBus.RaiseLocalEvent(armorConsole, new BeforeActivatableUIOpenEvent(SPlayer));
            var console = SSpawnAtPosition(ConsolePrototype, coords);
            var beacon = new SharedNavMapSystem.NavMapBeacon(SEntMan.GetNetEntity(serverTarget), Color.White, "", Vector2.Zero);
            var view = new AbductorBeaconChosenBuiMsg
            {
                Actor = SPlayer,
                UiKey = AbductorCameraConsoleUIKey.Key,
                Beacon = beacon,
            };
            SEntMan.EventBus.RaiseLocalEvent(console, view);

            var scan = new AbductorGizmoScanActionEvent { Performer = SPlayer, Target = serverTarget };
            SEntMan.EventBus.RaiseEvent(EventSource.Local, scan);
            Assert.That(scan.Handled, Is.True);
            var gizmo = new Entity<AbductorGizmoComponent>(serverItem, SEntMan.GetComponent<AbductorGizmoComponent>(serverItem));
            Assert.That(_abductor.GetGizmoAppearances(gizmo), Has.Count.EqualTo(1));
            var select = new AbductorSelectAppearanceActionEvent { Performer = SPlayer };
            SEntMan.EventBus.RaiseEvent(EventSource.Local, select);
            Assert.That(select.Handled, Is.True);
            Assert.That(_ui.IsUiOpen(serverItem, AbductorGizmoUiKey.Disguises, SPlayer), Is.True);
        });
    }

    [Test]
    public async Task AgentOpensVestSelectorForLinkedScientistsGizmo()
    {
        var scanner = ToServer(await PlaceInHands(GizmoPrototype));
        await Server.WaitPost(() =>
        {
            var coords = SEntMan.GetComponent<TransformComponent>(SPlayer).Coordinates;
            var console = SSpawnAtPosition("AbductorConsole", coords);
            var agent = SSpawnAtPosition("MobAbductorAgent", coords);
            SEntMan.EventBus.RaiseLocalEvent(console, new BeforeActivatableUIOpenEvent(SPlayer));
            SEntMan.EventBus.RaiseLocalEvent(scanner, new UseInHandEvent(SPlayer));
            var gizmo = new Entity<AbductorGizmoComponent>(scanner, SEntMan.GetComponent<AbductorGizmoComponent>(scanner));
            Assert.That(_abductor.TryScanAppearance(gizmo, SSpawnAtPosition("MobHuman", coords), SPlayer, false), Is.True);
            var snapshot = _abductor.GetGizmoAppearances(gizmo)[0];
            Assert.That(_inventory.TryGetSlotEntity(agent, "outerClothing", out var armor), Is.True);
            var vest = SEntMan.GetComponent<AbductorVestComponent>(armor!.Value);
            Assert.That(vest.SelectAppearanceAction, Is.Not.Null);
            Server.PlayerMan.SetAttachedEntity(ServerSession, agent);
            var action = vest.SelectAppearanceAction!.Value;
            var select = new AbductorSelectAppearanceActionEvent();
            SEntMan.System<SharedActionsSystem>().PerformAction(agent, (action, SEntMan.GetComponent<ActionComponent>(action)), select);
            Assert.That(select.Handled, Is.True);
            Assert.That(_ui.IsUiOpen(armor.Value, AbductorGizmoUiKey.Disguises, agent), Is.True);
            var message = new AbductorSelectAppearanceMessage(SEntMan.GetNetEntity(snapshot)) { Actor = agent, UiKey = AbductorGizmoUiKey.Disguises };
            SEntMan.EventBus.RaiseLocalEvent(armor.Value, message);
            Assert.That(vest.SelectedAppearance, Is.EqualTo(snapshot));
            Server.PlayerMan.SetAttachedEntity(ServerSession, SPlayer);
        });
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task EvictedActiveDisguiseAllowsFiveSecondsToChooseReplacement(bool chooseReplacement)
    {
        EntityUid agent = default;
        EntityUid previous = default;
        EntityUid replacement = default;
        await Server.WaitPost(() =>
        {
            var coords = SEntMan.GetComponent<TransformComponent>(SPlayer).Coordinates;
            SSpawnAtPosition("AbductorConsole", coords);
            var scientist = SSpawnAtPosition("MobAbductorScientist", coords);
            agent = SSpawnAtPosition("MobAbductorAgent", coords);
            var scanner = SSpawnAtPosition(GizmoPrototype, coords);
            Assert.That(HandSys.TryPickupAnyHand(scientist, scanner), Is.True);
            SEntMan.EventBus.RaiseLocalEvent(scanner, new UseInHandEvent(scientist));
            var gizmo = new Entity<AbductorGizmoComponent>(scanner, SEntMan.GetComponent<AbductorGizmoComponent>(scanner));
            Assert.That(_inventory.TryGetSlotEntity(agent, "outerClothing", out var armor), Is.True);
            var vest = new Entity<AbductorVestComponent>(armor!.Value, SEntMan.GetComponent<AbductorVestComponent>(armor.Value));
            for (var i = 0; i < 5; i++)
                Assert.That(_abductor.TryScanAppearance(gizmo, SSpawnAtPosition("MobHuman", coords), scientist, false), Is.True);
            previous = _abductor.GetGizmoAppearances(gizmo)[0];
            Assert.That(_abductor.TrySelectGizmoAppearance(gizmo, previous, scientist), Is.True);
            Assert.That(_abductor.TryUseVestAction(vest, agent), Is.True);
            Assert.That(_abductor.TryScanAppearance(gizmo, SSpawnAtPosition("MobHuman", coords), scientist, false), Is.True);
            Assert.That(SEntMan.GetComponent<AbductorDisguisedComponent>(agent).Snapshot, Is.EqualTo(previous));
            Assert.That(SEntMan.GetComponent<AbductorDisguisedComponent>(agent).SnapshotExpired, Is.True);
            replacement = _abductor.GetGizmoAppearances(gizmo)[0];
            if (chooseReplacement)
            {
                Assert.That(_abductor.TrySelectGizmoAppearance(gizmo, replacement, agent), Is.True);
                Assert.That(SEntMan.GetComponent<AbductorDisguisedComponent>(agent).Snapshot, Is.EqualTo(replacement));
            }
        });
        await RunSeconds(6);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.HasComponent<AbductorDisguisedComponent>(agent), Is.EqualTo(chooseReplacement));
            if (chooseReplacement)
                Assert.That(SEntMan.GetComponent<AbductorDisguisedComponent>(agent).Snapshot, Is.EqualTo(replacement));
            Assert.That(SEntMan.EntityExists(previous), Is.False);
        });
    }

    [Test]
    public async Task ScientistSelectsOnlyStoredAppearancesAndEvictionClearsSelection()
    {
        await Server.WaitPost(() =>
        {
            var coords = SEntMan.GetComponent<TransformComponent>(SPlayer).Coordinates;
            SSpawnAtPosition("AbductorConsole", coords);
            var scientist = SSpawnAtPosition("MobAbductorScientist", coords);
            var agent = SSpawnAtPosition("MobAbductorAgent", coords);
            var scanner = SSpawnAtPosition(GizmoPrototype, coords);
            Assert.That(HandSys.TryPickupAnyHand(scientist, scanner), Is.True);
            if (!_inventory.TryGetSlotEntity(agent, "outerClothing", out var wornVest))
            {
                wornVest = SSpawnAtPosition(AgentVestPrototype, coords);
                Assert.That(_inventory.TryEquip(agent, wornVest.Value, "outerClothing"), Is.True);
            }

            var gizmo = new Entity<AbductorGizmoComponent>(scanner, SEntMan.GetComponent<AbductorGizmoComponent>(scanner));
            var vest = new Entity<AbductorVestComponent>(wornVest.Value, SEntMan.GetComponent<AbductorVestComponent>(wornVest.Value));
            var mode = new UseInHandEvent(scientist);
            SEntMan.EventBus.RaiseLocalEvent(scanner, mode);

            var original = SSpawnAtPosition("MobHuman", coords);
            Assert.That(_abductor.TryScanAppearance(gizmo, original, scientist, false), Is.True);
            var selected = _abductor.GetGizmoAppearances(gizmo)[0];
            Assert.That(_abductor.TryScanAppearance(gizmo, original, scientist, false), Is.False);
            Assert.That(_abductor.GetGizmoAppearances(gizmo), Has.Count.EqualTo(1));
            Assert.That(_abductor.TrySelectGizmoAppearance(gizmo, selected, scientist), Is.True);
            Assert.That(_abductor.GetVestSelectedAppearance(vest), Is.EqualTo(selected));
            Assert.That(_abductor.TrySelectGizmoAppearance(gizmo, selected, agent), Is.True);
            Assert.That(_abductor.TrySelectGizmoAppearance(gizmo, original, scientist), Is.False);
            Assert.That(_abductor.GetVestSelectedAppearance(vest), Is.EqualTo(selected));

            for (var i = 0; i < 5; i++)
                Assert.That(_abductor.TryScanAppearance(gizmo, SSpawnAtPosition("MobHuman", coords), scientist, false), Is.True);

            Assert.That(_abductor.GetVestSelectedAppearance(vest), Is.Null);
        });
    }

    [TestCase("MobMonkey")]
    [TestCase("MobKobold")]
    [TestCase("MobInferiorVulpkanin")]
    public async Task ScansSupportedAnimals(string prototype)
    {
        var item = await PlaceInHands(GizmoPrototype);
        var serverItem = ToServer(item);
        await Server.WaitPost(() =>
        {
            var component = SEntMan.GetComponent<AbductorGizmoComponent>(serverItem);
            var gizmo = new Entity<AbductorGizmoComponent>(serverItem, component);
            var mode = new UseInHandEvent(SPlayer);
            SEntMan.EventBus.RaiseLocalEvent(serverItem, mode);

            var coordinates = SEntMan.GetComponent<TransformComponent>(SPlayer).Coordinates;
            var animal = SSpawnAtPosition(prototype, coordinates);
            Assert.That(_abductor.TryScanAppearance(gizmo, animal, SPlayer, false), Is.True);
            Assert.That(_abductor.GetGizmoAppearances(gizmo), Has.Count.EqualTo(1));
        });
    }

    [Test]
    public async Task DisguiseKeepsRealEquipmentAndDamageRevealsAgent()
    {
        EntityUid agent = default;
        EntityUid scientist = default;
        EntityUid armor = default;
        EntityUid agentUniform = default;
        EntityUid projection = default;
        NetEntity projectionNet = default;
        await Server.WaitPost(() =>
        {
            var coords = SEntMan.GetComponent<TransformComponent>(SPlayer).Coordinates;
            SSpawnAtPosition("AbductorConsole", coords);
            scientist = SSpawnAtPosition("MobAbductorScientist", coords);
            agent = SSpawnAtPosition("MobAbductorAgent", coords);
            var scanner = SSpawnAtPosition(GizmoPrototype, coords);
            Assert.That(HandSys.TryPickupAnyHand(scientist, scanner), Is.True);
            Assert.That(_inventory.TryGetSlotEntity(agent, "outerClothing", out var wornArmor), Is.True);
            Assert.That(_inventory.TryGetSlotEntity(agent, "jumpsuit", out var wornUniform), Is.True);
            armor = wornArmor!.Value;
            agentUniform = wornUniform!.Value;
            var vest = new Entity<AbductorVestComponent>(armor, SEntMan.GetComponent<AbductorVestComponent>(armor));
            var gizmo = new Entity<AbductorGizmoComponent>(scanner, SEntMan.GetComponent<AbductorGizmoComponent>(scanner));
            SEntMan.EventBus.RaiseLocalEvent(scanner, new UseInHandEvent(scientist));
            var original = SSpawnAtPosition("MobHuman", coords);
            var uniform = SSpawnAtPosition("ClothingUniformJumpsuitColorGrey", coords);
            Assert.That(_inventory.TryEquip(original, uniform, "jumpsuit", force: true), Is.True);
            Assert.That(_abductor.TryScanAppearance(gizmo, original, scientist, false), Is.True);
            Assert.That(_abductor.TrySelectGizmoAppearance(gizmo, _abductor.GetGizmoAppearances(gizmo)[0], scientist), Is.True);
            Assert.That(_abductor.TryUseVestAction(vest, agent), Is.True);
            Assert.That(_inventory.TryGetSlotEntity(agent, "outerClothing", out var stillWorn), Is.True);
            Assert.That(stillWorn, Is.EqualTo(armor));
            Assert.That(SEntMan.TryGetComponent<AbductorDisguisedComponent>(agent, out var disguised), Is.True);
            projection = disguised!.Projection;
            projectionNet = SEntMan.GetNetEntity(projection);
            Assert.That(_inventory.TryGetSlotEntity(disguised!.Projection, "jumpsuit", out var fake), Is.True);
            Assert.That(fake, Is.Not.EqualTo(uniform));
        });

        await RunTicksSync(10);
        EntityUid heldItem = default;
        await Server.WaitPost(() =>
        {
            heldItem = SSpawnAtPosition("Stunbaton", SEntMan.GetComponent<TransformComponent>(agent).Coordinates);
            Assert.That(HandSys.TryPickupAnyHand(agent, heldItem), Is.True);
        });
        await RunTicksSync(10);
        await Client.WaitPost(() =>
        {
            var clientAgent = ToClient(agent);
            var clientProjection = ToClient(projection);
            Assert.That(CEntMan.GetComponent<SpriteComponent>(clientAgent).Visible, Is.False);
            Assert.That(CEntMan.GetComponent<SpriteComponent>(clientProjection).Visible, Is.True);
            Assert.That(CEntMan.GetComponent<SpriteComponent>(clientProjection).AllLayers.Count(), Is.GreaterThan(1));
            var slots = CEntMan.GetComponent<InventorySlotsComponent>(clientProjection);
            Assert.That(slots.VisualLayerKeys.TryGetValue("jumpsuit", out var layers) && layers.Count > 0, Is.True);
            var hands = CEntMan.GetComponent<HandsComponent>(clientAgent);
            var handLayers = hands.RevealedLayers.Values.SelectMany(keys => keys).ToArray();
            Assert.That(handLayers, Is.Not.Empty);
            var sprites = CEntMan.System<SpriteSystem>();
            Assert.That(handLayers.Any(key => sprites.LayerMapTryGet(clientProjection, key, out _, false)), Is.True);
        });

        await Server.WaitPost(() => Assert.That(HandSys.TryDrop(agent, heldItem), Is.True));
        await RunTicksSync(10);
        await Client.WaitPost(() =>
        {
            var sprites = CEntMan.System<SpriteSystem>();
            var clientProjection = ToClient(projection);
            Assert.That(sprites.LayerMapTryGet(clientProjection, "inhand-left", out _, false), Is.False);
            Assert.That(sprites.LayerMapTryGet(clientProjection, "inhand-right", out _, false), Is.False);
        });

        await Interact(projection, new EntityCoordinates(projection, Vector2.Zero), awaitDoAfters: false);
        await Server.WaitPost(() =>
        {
            Assert.That(_ui.IsUiOpen(projection, StrippingUiKey.Key, SPlayer), Is.True);
            Assert.That(_ui.IsUiOpen(agent, StrippingUiKey.Key, SPlayer), Is.False);
        });
        await PlaceInHands("Stunbaton", enableToggleable: true);
        await RunSeconds(2);
        await AttemptLightAttack(projectionNet);
        await Server.WaitPost(() =>
        {
            Assert.That(SEntMan.GetComponent<StaminaComponent>(agent).StaminaDamage, Is.GreaterThan(0));
            Assert.That(SEntMan.HasComponent<AbductorDisguisedComponent>(agent), Is.True);
        });

        await Server.WaitPost(() =>
        {
            Assert.That(_inventory.TryUnequip(scientist, projection, "jumpsuit", force: true), Is.True);
            Assert.That(_inventory.TryGetSlotEntity(projection, "jumpsuit", out _), Is.False);
            Assert.That(_inventory.TryGetSlotEntity(agent, "jumpsuit", out var stillUniform), Is.True);
            Assert.That(stillUniform, Is.EqualTo(agentUniform));
            var extra = SSpawnAtPosition("ClothingUniformJumpsuitColorGrey", SEntMan.GetComponent<TransformComponent>(agent).Coordinates);
            Assert.That(_inventory.CanEquip(scientist, projection, extra, "jumpsuit", out _), Is.False);
        });
        await RunTicksSync(5);
        await Client.WaitPost(() =>
        {
            var slots = CEntMan.GetComponent<InventorySlotsComponent>(ToClient(projection));
            Assert.That(!slots.VisualLayerKeys.TryGetValue("jumpsuit", out var layers) || layers.Count == 0, Is.True);
        });
        await Server.WaitPost(() =>
        {
            Assert.That(_switch.Switch(armor, "combat"), Is.True);
            Assert.That(SEntMan.HasComponent<AbductorDisguisedComponent>(agent), Is.False);
            Assert.That(_switch.Switch(armor, "stealth"), Is.True);
            var vest = new Entity<AbductorVestComponent>(armor, SEntMan.GetComponent<AbductorVestComponent>(armor));
            Assert.That(_abductor.TryUseVestAction(vest, agent), Is.True);
            projection = SEntMan.GetComponent<AbductorDisguisedComponent>(agent).Projection;
        });
        await Drop();
        await PlaceInHands("Handcuffs");
        await Interact(projection, new EntityCoordinates(projection, Vector2.Zero));
        await Server.WaitPost(() =>
        {
            Assert.That(SEntMan.GetComponent<CuffableComponent>(agent).CuffedHandCount, Is.GreaterThan(0));
            SEntMan.System<DamageableSystem>().TryChangeDamage(agent, new DamageSpecifier { DamageDict = { ["Blunt"] = 1 } });
            Assert.That(SEntMan.HasComponent<AbductorDisguisedComponent>(agent), Is.False);
            Assert.That(_inventory.TryGetSlotEntity(agent, "outerClothing", out var stillWorn), Is.True);
            Assert.That(stillWorn, Is.EqualTo(armor));
        });
    }

    [TestCase("MobMonkey")]
    [TestCase("MobKobold")]
    [TestCase("MobInferiorVulpkanin")]
    public async Task AnimalProjectionRevealsOnDamage(string prototype)
    {
        EntityUid agent = default;
        EntityUid snapshot = default;
        EntityUid projection = default;
        await Server.WaitPost(() =>
        {
            var coords = SEntMan.GetComponent<TransformComponent>(SPlayer).Coordinates;
            SSpawnAtPosition("AbductorConsole", coords);
            var scientist = SSpawnAtPosition("MobAbductorScientist", coords);
            agent = SSpawnAtPosition("MobAbductorAgent", coords);
            var scanner = SSpawnAtPosition(GizmoPrototype, coords);
            Assert.That(HandSys.TryPickupAnyHand(scientist, scanner), Is.True);
            Assert.That(_inventory.TryGetSlotEntity(agent, "outerClothing", out var armor), Is.True);
            var vest = new Entity<AbductorVestComponent>(armor!.Value, SEntMan.GetComponent<AbductorVestComponent>(armor.Value));
            var gizmo = new Entity<AbductorGizmoComponent>(scanner, SEntMan.GetComponent<AbductorGizmoComponent>(scanner));
            SEntMan.EventBus.RaiseLocalEvent(scanner, new UseInHandEvent(scientist));
            var animal = SSpawnAtPosition(prototype, coords);
            Assert.That(_abductor.TryScanAppearance(gizmo, animal, scientist, false), Is.True);
            snapshot = _abductor.GetGizmoAppearances(gizmo)[0];
            Assert.That(_abductor.TrySelectGizmoAppearance(gizmo, snapshot, scientist), Is.True);
            Assert.That(_abductor.TryUseVestAction(vest, agent), Is.True);
            var disguised = SEntMan.GetComponent<AbductorDisguisedComponent>(agent);
            projection = disguised.Projection;
            Assert.That(SEntMan.GetComponent<AbductorProjectionComponent>(projection).Source, Is.EqualTo(snapshot));
        });
        await RunTicksSync(10);
        await Client.WaitPost(() =>
        {
            var visible = CEntMan.GetComponent<SpriteComponent>(ToClient(projection));
            var source = CEntMan.GetComponent<SpriteComponent>(ToClient(snapshot));
            Assert.That(visible.Visible, Is.True);
            Assert.That(source.Visible, Is.False);
            var sourceStates = source.AllLayers.Select(x => x.RsiState).ToArray();
            Assert.That(visible.AllLayers.Take(sourceStates.Length).Select(x => x.RsiState).ToArray(), Is.EqualTo(sourceStates));
        });
        await Server.WaitPost(() =>
        {
            SEntMan.System<DamageableSystem>().TryChangeDamage(agent, new DamageSpecifier { DamageDict = { ["Blunt"] = 5 } });
            Assert.That(SEntMan.HasComponent<AbductorDisguisedComponent>(agent), Is.False);
        });
    }

    [Test]
    public async Task DeletingAgentPreservesStoredAppearance()
    {
        await Server.WaitPost(() =>
        {
            var coords = SEntMan.GetComponent<TransformComponent>(SPlayer).Coordinates;
            SSpawnAtPosition("AbductorConsole", coords);
            var scientist = SSpawnAtPosition("MobAbductorScientist", coords);
            var agent = SSpawnAtPosition("MobAbductorAgent", coords);
            var scanner = SSpawnAtPosition(GizmoPrototype, coords);
            Assert.That(HandSys.TryPickupAnyHand(scientist, scanner), Is.True);
            Assert.That(_inventory.TryGetSlotEntity(agent, "outerClothing", out var armor), Is.True);
            var vest = new Entity<AbductorVestComponent>(armor!.Value, SEntMan.GetComponent<AbductorVestComponent>(armor.Value));
            var gizmo = new Entity<AbductorGizmoComponent>(scanner, SEntMan.GetComponent<AbductorGizmoComponent>(scanner));
            SEntMan.EventBus.RaiseLocalEvent(scanner, new UseInHandEvent(scientist));
            Assert.That(_abductor.TryScanAppearance(gizmo, SSpawnAtPosition("MobHuman", coords), scientist, false), Is.True);
            var snapshot = _abductor.GetGizmoAppearances(gizmo)[0];
            Assert.That(_abductor.TrySelectGizmoAppearance(gizmo, snapshot, scientist), Is.True);
            Assert.That(_abductor.TryUseVestAction(vest, agent), Is.True);
            var projection = SEntMan.GetComponent<AbductorDisguisedComponent>(agent).Projection;
            SEntMan.DeleteEntity(projection);
            Assert.That(SEntMan.EntityExists(snapshot), Is.True);
            Assert.That(SEntMan.HasComponent<AbductorDisguisedComponent>(agent), Is.False);
            Assert.That(_abductor.TryUseVestAction(vest, agent), Is.True);
            SEntMan.DeleteEntity(agent);
            Assert.That(SEntMan.EntityExists(snapshot), Is.True);
            Assert.That(SEntMan.GetComponent<TransformComponent>(snapshot).ParentUid, Is.EqualTo(gizmo.Comp.ScanMap));
        });
    }
}
