using Content.Shared.StationAi;
using Content.Client._Sunrise.CartridgeLoader.Cartridges;
using Content.Client._Sunrise.Photography;
using Content.Server._Sunrise.Photography;
using Content.Shared._Sunrise.Photography;
using Robust.Shared.Map.Components;
using System.Collections.Generic;
using System.Linq;
using Robust.Client.UserInterface;
using Content.Client.UserInterface.Controls;
using Content.Shared.Actions;
using Content.Shared.ActionBlocker;
using System.Numerics;
using Content.Client._Sunrise.Silicons;
using Content.Server._Sunrise.Silicons;
using Content.Server.Station.Systems;
using Content.Server.Silicons.Laws;
using Content.Server.Research.Systems;
using Content.Shared.Robotics;
using Content.Shared.Robotics.Components;
using Content.Shared.DeviceNetwork.Components;
using Content.Shared.Lock;
using Content.Shared.Silicons.Laws;
using Content.Shared.Silicons.Laws.Components;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared._Sunrise.Silicons;
using Content.Shared.Movement.Components;
using Content.Shared.Pinpointer;
using Content.Shared.Silicons.StationAi;
using Content.Shared.Station.Components;
using Content.Shared.UserInterface;
using Robust.Server.Player;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._Sunrise.Silicons;

[TestFixture]
public sealed class StationAiBorgParentTest
{
    [Test]
    public async Task AiPhotoUsesEyeAndOnlyActiveCoverage()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true, Fresh = true });
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        var players = server.ResolveDependency<IPlayerManager>();
        var transform = server.System<SharedTransformSystem>();
        var ai = server.System<SharedStationAiSystem>();
        var parents = server.System<StationAiBorgParentSystem>();
        var store = server.System<PhotoStoreSystem>();
        EntityCoordinates At(int x) => map.GridCoords.Offset(new Vector2(x + 0.5f, 0.5f));
        EntityUid brain = default, core = default, camera = default;
        PhotoSnapshot snapshot = null!;
        await server.WaitAssertion(() =>
        {
            SunriseTestHelpers.EnsureFloor(server.System<SharedMapSystem>(),
                server.ResolveDependency<ITileDefinitionManager>(), map.Grid, map.GridCoords, 10);
            em.GetComponent<MapComponent>(map.MapUid).LightingEnabled = false;
            core = em.SpawnEntity("PlayerStationAiEmpty", At(-9));
            brain = em.SpawnEntity("StationAiBrain", At(-9));
            em.RemoveComponent<InputMoverComponent>(brain);
            var containers = server.System<SharedContainerSystem>();
            Assert.That(containers.Insert(brain, containers.GetContainer(core, StationAiCoreComponent.Container)), Is.True);
            players.SetAttachedEntity(players.Sessions.First(), brain);
            camera = em.SpawnEntity("Wrench", At(-7));
            em.EnsureComponent<StationAiVisionComponent>(camera);
            em.SpawnEntity("Pen", At(1));
            em.SpawnEntity("Paper", At(0));
        });
        await pair.RunTicksSync(5);
        await server.WaitAssertion(() =>
        {
            var eye = em.GetComponent<StationAiCoreComponent>(core).RemoteEntity!.Value;
            transform.SetCoordinates(eye, At(0));
            Assert.That(server.System<IntrinsicUISystem>().InteractUI(brain, SiliconGalleryKey.Key), Is.True);
            var vision = em.GetComponent<StationAiVisionComponent>(camera);
            ai.SetVisionEnabled((camera, vision), false);
            Assert.That(parents.TryAiSnapshot(brain, 0, true), Is.False);
            Assert.That(store.Count(brain), Is.Zero);
            ai.SetVisionEnabled((camera, vision), true);
            Assert.That(parents.TryAiSnapshot(brain, 0, true), Is.True);
            var photo = em.GetComponent<BorgPhotoAlbumComponent>(brain).Photos.Single();
            snapshot = store.Read(brain, photo.Link)!.Value.Scene;
            Assert.That(snapshot.ViewerOffset, Is.EqualTo(Vector2.Zero));
            Assert.That(snapshot.Layers.Any(l => l.Prototype == "Paper"), Is.True);
            Assert.That(snapshot.Layers.Any(l => l.Prototype is "StationAiHolo" or "Pen"), Is.False);
            var flash = em.EntityQuery<MetaDataComponent, TransformComponent>()
                .Single(e => e.Item1.EntityPrototype?.ID == "PhotoFlashEffect").Item2;
            Assert.That(transform.GetWorldPosition(flash), Is.EqualTo(transform.GetWorldPosition(camera)));
            players.SetAttachedEntity(players.Sessions.First(), null);
        });
        await pair.Client.WaitAssertion(() =>
        {
            var mask = PhotoReplayControl.BuildBlindSpots(snapshot);
            Assert.That(mask, Is.Not.Empty);
            Assert.That(mask!.Any(rect => rect.Contains(new Vector2(0.9f, 0.5f))), Is.True);
            Assert.That(mask.Any(rect => rect.Contains(new Vector2(0.5f))), Is.False);
            Assert.That(PhotoReplayControl.CreateEye(snapshot, map.MapId).DrawFov, Is.False);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task LoadLawsTrackingAndCardTransfer()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        var parents = server.System<StationAiBorgParentSystem>();
        var nav = server.System<StationAiNavigationSystem>();
        var laws = server.System<SiliconLawSystem>();
        var containers = server.System<SharedContainerSystem>();
        var transform = server.System<SharedTransformSystem>();
        EntityCoordinates At(int x) => map.GridCoords.Offset(new Vector2(x, 0));
        EntityUid brain = default, second = default, core = default, borg = default, other = default;

        await server.WaitAssertion(() =>
        {
            SunriseTestHelpers.EnsureFloor(server.System<SharedMapSystem>(),
                server.ResolveDependency<ITileDefinitionManager>(), map.Grid, map.GridCoords, 9);
            EntityUid Install(EntityUid chassis)
            {
                var ai = em.SpawnEntity("StationAiBrain", At(0));
                em.RemoveComponent<InputMoverComponent>(ai);
                Assert.That(containers.Insert(ai, containers.GetContainer(chassis, StationAiCoreComponent.Container)), Is.True);
                return ai;
            }

            core = em.SpawnEntity("PlayerStationAiEmpty", At(-6));
            brain = Install(core);
            second = Install(em.SpawnEntity("PlayerStationAiEmpty", At(6)));
            borg = em.SpawnEntity("PlayerBorgBattery", At(-4));
            other = em.SpawnEntity("BorgChassisSelectable", At(-3));
            Assert.That(parents.ResolveParent(borg), Is.EqualTo(brain));
            Assert.That(parents.ResolveParent(other), Is.EqualTo(second));
            Assert.That(parents.SameNetwork(brain, borg), Is.True);
            Assert.That(parents.SameNetwork(other, borg), Is.False);
            laws.SetLaws([new SiliconLaw { LawString = "Integration test", Order = 1 }], brain);
        });

        await pair.RunSeconds(1.2f);
        await server.WaitAssertion(() =>
        {
            Assert.That(laws.GetLaws(borg).Laws.Single().LawString, Is.EqualTo("Integration test"));
            Assert.That(laws.GetLaws(borg).Laws, Is.Not.SameAs(laws.GetLaws(brain).Laws));
            Assert.That(laws.GetLaws(other).Laws[0].LawString, Is.Not.EqualTo("Integration test"));
            Assert.That(nav.GetDestinations(brain).Single(d => d.IsBorg).Status!.Value.Charge, Is.Positive);
            Assert.That(nav.CanTrack((second, null), borg, true), Is.False);
            var blocker = server.System<ActionBlockerSystem>();
            Assert.That(blocker.CanMove(borg), Is.True);
            Assert.That(nav.TryCommand((second, null), borg, BorgCommand.Lock), Is.False);
            Assert.That(nav.TryCommand((brain, null), borg, BorgCommand.Lock), Is.True);
            Assert.That(blocker.CanMove(borg), Is.False);
            Assert.That(nav.TryCommand((brain, null), borg, BorgCommand.Lock), Is.False);
            Assert.That(nav.TryCommand((brain, null), borg, BorgCommand.Release), Is.True);
            Assert.That(blocker.CanMove(borg), Is.True);
            var console = em.SpawnEntity("ComputerRoboticsControl", At(2));
            var robotics = server.System<RoboticsConsoleSystem>();
            var address = em.GetComponent<DeviceNetworkComponent>(borg).Address;
            var control = em.GetComponent<RoboticsConsoleComponent>(console);
            var data = new CyborgControlData(null, "test", "test", 1, 1, 0, true, true)
            {
                Chassis = em.GetNetEntity(borg),
                Timeout = TimeSpan.MaxValue,
            };
            var packet = new Content.Shared.DeviceNetwork.Events.DeviceNetworkPacketEvent<RoboticsCyborgDataPayload>(
                0, null, 0, address, (borg, em.GetComponent<DeviceNetworkComponent>(borg)),
                new RoboticsCyborgDataPayload { Data = data });
            em.EventBus.RaiseLocalEvent(console, ref packet);
            server.System<LockSystem>().Unlock(console, null);
            Assert.That(robotics.CanLockBorg((console, control), second, address), Is.False);
            Assert.That(robotics.TryLockBorg((console, control), brain, address), Is.True);
            Assert.That(em.HasComponent<BorgLockdownComponent>(borg), Is.True);
            Assert.That(robotics.TryLockBorg((console, control), brain, address), Is.True);
            Assert.That(em.HasComponent<BorgLockdownComponent>(borg), Is.False);
            Assert.That(blocker.CanMove(borg), Is.True);
            Assert.That(nav.TryTrack((brain, null), borg), Is.True);
            var eye = em.GetComponent<StationAiCoreComponent>(core).RemoteEntity!.Value;
            Assert.That(em.GetComponent<TransformComponent>(eye).ParentUid, Is.EqualTo(borg));
            transform.SetCoordinates(borg, At(-2));
            Assert.That(transform.GetWorldPosition(eye), Is.EqualTo(transform.GetWorldPosition(borg)));
        });
        await pair.RunTicksSync(3);
        await server.WaitAssertion(() =>
        {
            var eye = em.GetComponent<StationAiCoreComponent>(core).RemoteEntity!.Value;
            Assert.That(transform.GetWorldPosition(eye), Is.EqualTo(transform.GetWorldPosition(borg)));
            Assert.That(nav.TryTrack((brain, null), borg), Is.True);
            Assert.That(em.GetComponent<TransformComponent>(eye).ParentUid, Is.Not.EqualTo(borg));
            Assert.That(nav.TryTrack((brain, null), borg), Is.True);
            var slot = containers.GetContainer(core, StationAiCoreComponent.Container);
            containers.Remove(brain, slot, force: true);
            var card = em.SpawnEntity("Intellicard", At(1));
            Assert.That(containers.Insert(brain, containers.GetContainer(card, StationAiCoreComponent.Container)), Is.True);
            Assert.That(nav.CanCommand((brain, null), borg, BorgCommand.Destroy), Is.False);
            Assert.That(parents.ResolveParent(borg), Is.Null);
            Assert.That(parents.SameNetwork(brain, borg), Is.False);
            Assert.That(laws.GetLaws(borg).Laws.Single().LawString, Is.EqualTo("Integration test"));
            Assert.That(em.System<PhotoStoreSystem>().TryStore(borg, PhotoSource.Silicon,
                new PhotoSnapshot(1, [], []), out var link), Is.True);
            em.EnsureComponent<BorgPhotoAlbumComponent>(borg).Photos.Add(new BorgPhoto("Borg", link));
        });
        PhotoLink oldest = default;
        await pair.RunSeconds(1.2f);
        await server.WaitAssertion(() =>
        {
            Assert.That(em.HasComponent<BorgPhotoAlbumComponent>(brain), Is.False);
            Assert.That(em.HasComponent<StationAiTrackingComponent>(brain), Is.False);
            var store = em.System<PhotoStoreSystem>();
            var album = em.EnsureComponent<BorgPhotoAlbumComponent>(brain);
            for (var i = 0; i < SiliconGalleryState.AiCapacity; i++)
            {
                Assert.That(store.TryStore(brain, PhotoSource.Silicon, new PhotoSnapshot(1, [], []), out var link), Is.True);
                album.Photos.Add(new BorgPhoto("AI", link));
            }
            oldest = album.Photos[0].Link;
            var slot = containers.GetContainer(core, StationAiCoreComponent.Container);
            Assert.That(containers.Insert(brain, slot), Is.True);
            Assert.That(parents.ResolveParent(borg), Is.EqualTo(brain));
        });
        await pair.RunSeconds(1.2f);
        await server.WaitAssertion(() =>
        {
            var album = em.GetComponent<BorgPhotoAlbumComponent>(brain);
            Assert.That(album.Photos, Has.Count.EqualTo(SiliconGalleryState.AiCapacity));
            Assert.That(album.DeletedCopies, Does.Contain(oldest.Id));
            Assert.That(album.Photos[^1].Link.Id, Is.EqualTo(em.GetComponent<BorgPhotoAlbumComponent>(borg).Photos.Single().Link.Id));
            Assert.That(em.System<PhotoStoreSystem>().Count(brain), Is.EqualTo(SiliconGalleryState.AiCapacity));
            Assert.That(em.HasComponent<BorgPhotoAlbumComponent>(second), Is.False);
            server.System<MobStateSystem>().ChangeMobState(brain, MobState.Dead);
            Assert.That(parents.ResolveParent(borg), Is.Null);
            Assert.That(parents.IsLinked(borg, brain), Is.False);
        });
        await pair.CleanReturnAsync();
    }

    private static IEnumerable<T> FindControls<T>(Control control) where T : Control
    {
        if (control is T button)
            yield return button;

        foreach (var child in control.Children)
        {
            foreach (var command in FindControls<T>(child))
            {
                yield return command;
            }
        }
    }

    [Test]
    public async Task TwoAiShareStationButNotBorgs()
    {
        // Проверяем полный исходный снимок двух ядер без дельт от предыдущего подключения.
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Fresh = true, Dirty = true });
        var client = pair.Client;
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        var players = server.ResolveDependency<IPlayerManager>();
        NetEntity netBrain = default, netBorg = default;
        var parents = server.System<StationAiBorgParentSystem>();
        var navigation = server.System<StationAiNavigationSystem>();
        var transform = server.System<SharedTransformSystem>();
        var containers = server.System<SharedContainerSystem>();
        EntityCoordinates Position(int x) => map.GridCoords.Offset(new Vector2(x, 0));
        EntityUid brainA = default, brainB = default, coreA = default, borgA = default, borgB = default, beacon = default;

        await server.WaitAssertion(() =>
        {
            SunriseTestHelpers.EnsureFloor(server.System<SharedMapSystem>(),
                server.ResolveDependency<ITileDefinitionManager>(), map.Grid, map.GridCoords, 7);
            var station = em.SpawnEntity(null, map.GridCoords);
            em.AddComponent<StationDataComponent>(station);
            server.System<StationSystem>().AddGridToStation(station, map.Grid);
            em.EnsureComponent<NavMapComponent>(map.Grid);
            beacon = em.SpawnEntity("BaseStationBeacon", Position(1));

            EntityUid Install(EntityUid core)
            {
                var brain = em.SpawnEntity("StationAiBrain", map.GridCoords);
                em.RemoveComponent<InputMoverComponent>(brain);
                Assert.That(containers.Insert(brain, containers.GetContainer(core, StationAiCoreComponent.Container)), Is.True);
                return brain;
            }

            coreA = em.SpawnEntity("PlayerStationAiEmpty", Position(-5));
            brainA = Install(coreA);
            brainB = Install(em.SpawnEntity("PlayerStationAiEmpty", Position(5)));
            borgA = em.SpawnEntity("PlayerBorgBattery", Position(-3));
            borgB = em.SpawnEntity("BorgChassisGeneric", Position(3));
        });

        await pair.RunTicksSync(3);
        await server.WaitAssertion(() =>
        {
            Assert.That(parents.IsLinked(borgA, brainA), Is.True);
            Assert.That(parents.IsLinked(borgB, brainB), Is.True);
            var intrinsic = em.GetComponent<IntrinsicUIComponent>(brainA);
            Assert.That(intrinsic.UIs[StationAiNavigationKey.Key].ToggleActionEntity, Is.Not.Null);
            Assert.That(intrinsic.UIs[StationAiBorgsKey.Key].ToggleActionEntity, Is.Not.Null);
            Assert.That(intrinsic.UIs[SiliconGalleryKey.Key].ToggleActionEntity, Is.Not.Null);
            Assert.That(em.GetComponent<IntrinsicUIComponent>(borgA).UIs[SiliconGalleryKey.Key].ToggleActionEntity, Is.Not.Null);
            Assert.That(server.System<SharedActionsSystem>().GetActions(borgA).Count(action =>
                em.GetComponent<MetaDataComponent>(action.Owner).EntityPrototype?.ID is
                    "SunriseActionBorgSnapshot" or "SunriseActionSiliconGallery"), Is.EqualTo(1));
            netBrain = em.GetNetEntity(brainA);
            players.SetAttachedEntity(players.Sessions.First(), brainA);
        });

        // Клиент должен получить управление ИИ до открытия его интерфейсов.
        await pair.RunTicksSync(5);
        await server.WaitAssertion(() =>
        {
            Assert.That(server.System<IntrinsicUISystem>().InteractUI(brainA, StationAiNavigationKey.Key), Is.True);
            Assert.That(server.System<IntrinsicUISystem>().InteractUI(brainA, StationAiBorgsKey.Key), Is.True);
            Assert.That(server.System<IntrinsicUISystem>().InteractUI(brainA, SiliconGalleryKey.Key), Is.True);
        });
        await pair.RunSeconds(0.5f);
        await client.WaitAssertion(() =>
        {
            var brain = client.EntMan.GetEntity(netBrain);
            var ui = client.System<SharedUserInterfaceSystem>();
            Assert.That(ui.TryGetOpenUi(brain, StationAiNavigationKey.Key, out var bui), Is.True);
            Assert.That(bui, Is.TypeOf<StationAiNavigationBoundUserInterface>());
            Assert.That(ui.TryGetUiState<StationAiNavigationState>(brain, StationAiNavigationKey.Key, out var navState), Is.True);
            Assert.That(navState!.Destinations, Has.Count.EqualTo(1));
            Assert.That(ui.TryGetOpenUi(brain, StationAiBorgsKey.Key, out var borgsBui), Is.True);
            Assert.That(borgsBui, Is.TypeOf<StationAiBorgsBoundUserInterface>());
            Assert.That(ui.TryGetUiState<StationAiBorgsState>(brain, StationAiBorgsKey.Key, out var borgsState), Is.True);
            Assert.That(borgsState!.Destinations, Has.Count.EqualTo(1));
            Assert.That(ui.TryGetOpenUi(brain, SiliconGalleryKey.Key, out var album), Is.True);
            Assert.That(album, Is.TypeOf<SiliconGalleryBoundUserInterface>());
            Assert.That(ui.TryGetUiState<SiliconGalleryState>(brain, SiliconGalleryKey.Key, out var photos), Is.True);
            Assert.That(photos!.IsBorg, Is.False);

            // Заряд изменился между первым и вторым кликом по команде.
            using var navWindow = new StationAiNavigationWindow();
            navWindow.Populate(navState);
            using var window = new StationAiBorgsWindow();
            window.Populate(borgsState);
            var button = FindControls<ConfirmButton>(window).Last();
            button.IsConfirming = true;
            var changed = new StationAiBorgsState(borgsState.Destinations.Select(d =>
                d.Status is { } status ? d with { Status = status with { Charge = 43 } } : d).ToList(),
                borgsState.Tracking, borgsState.DestroyCooldown);
            window.Populate(changed);
            Assert.That(FindControls<ConfirmButton>(window).Last(), Is.SameAs(button));
            Assert.That(button.IsConfirming, Is.True);
        });
        await server.WaitAssertion(() =>
        {
            var beacons = navigation.GetBeacons(brainA);
            var borgs = navigation.GetBorgs(brainA);
            Assert.That(beacons.Any(d => d.Target == em.GetNetEntity(beacon)), Is.True);
            Assert.That(beacons.Any(d => d.IsBorg), Is.False);
            Assert.That(borgs.Any(d => d.Target == em.GetNetEntity(borgA)), Is.True);
            Assert.That(borgs.Any(d => d.Target == em.GetNetEntity(borgB)), Is.False);
            var eye = em.GetComponent<StationAiCoreComponent>(coreA).RemoteEntity!.Value;
            Assert.That(navigation.TryTrack((brainA, null), borgA), Is.True);
            Assert.That(navigation.TryJump((brainA, null), beacon), Is.True);
            Assert.That(em.HasComponent<StationAiTrackingComponent>(brainA), Is.False);
            Assert.That(em.GetComponent<TransformComponent>(eye).ParentUid, Is.Not.EqualTo(borgA));
            Assert.That(server.System<SharedUserInterfaceSystem>().IsUiOpen(brainA, StationAiNavigationKey.Key), Is.True);
            Assert.That(server.System<SharedUserInterfaceSystem>().IsUiOpen(brainA, StationAiBorgsKey.Key), Is.True);
            Assert.That(transform.GetWorldPosition(eye), Is.EqualTo(transform.GetWorldPosition(beacon)));
            transform.Unanchor(beacon, em.GetComponent<TransformComponent>(beacon));
            Assert.That(navigation.CanJump((brainA, null), beacon, quiet: true), Is.False);
            Assert.That(navigation.CanJump((brainA, null), borgB, quiet: true), Is.False);

            // После открытия окна борги поменялись местами, но не родителями.
            transform.SetCoordinates(borgA, Position(4));
            transform.SetCoordinates(borgB, Position(-4));
            Assert.That(navigation.TryJump((brainA, null), borgA), Is.True);
            Assert.That(transform.GetWorldPosition(eye), Is.EqualTo(transform.GetWorldPosition(borgA)));
            var late = em.SpawnEntity("PlayerBorgBattery", Position(6));
            Assert.That(parents.ResolveParent(late), Is.EqualTo(brainB));
            netBorg = em.GetNetEntity(late);
            players.SetAttachedEntity(players.Sessions.First(), late);
            Assert.That(server.System<SharedUserInterfaceSystem>().TryOpenUi(late, SiliconLawsUiKey.Key, late), Is.True);
        });
        await pair.RunSeconds(0.5f);
        await server.WaitAssertion(() =>
        {
            var late = em.GetEntity(netBorg);
            em.GetComponent<MapComponent>(map.MapUid).LightingEnabled = false;
            Assert.That(server.System<IntrinsicUISystem>().InteractUI(late, SiliconGalleryKey.Key), Is.True);
            Assert.That(server.System<SharedUserInterfaceSystem>().TryGetUiState<SiliconLawBuiState>(
                late, SiliconLawsUiKey.Key, out var state), Is.True);
            Assert.That(state!.ParentAi, Is.EqualTo(em.GetComponent<MetaDataComponent>(brainB).EntityName));
        });
        await pair.RunSeconds(0.5f);
        await client.WaitAssertion(() =>
        {
            var borg = client.EntMan.GetEntity(netBorg);
            var ui = client.System<SharedUserInterfaceSystem>();
            Assert.That(ui.TryGetOpenUi(borg, SiliconGalleryKey.Key, out var album), Is.True);
            Assert.That(ui.TryGetUiState<SiliconGalleryState>(borg, SiliconGalleryKey.Key, out var state), Is.True);
            Assert.That(state!.IsBorg, Is.True);
            var camera = FindControls<PhotoUiFragment>(client.Resolve<IUserInterfaceManager>().RootControl).Single();
            Assert.That(camera.FindControl<Control>("CameraView").Visible, Is.True);
            Assert.That(camera.FindControl<Control>("CameraTabs").Visible, Is.True);
            var tabs = camera.FindControl<Control>("CameraTabs");
            var shared = camera.FindControl<Robust.Client.UserInterface.Controls.Button>("SharedAlbumBtn");
            Assert.That(shared.Visible, Is.True);
            Assert.That(shared.Parent, Is.SameAs(tabs));
            Assert.That(camera.FindControl<Control>("GalleryTabBtn").Parent, Is.SameAs(tabs));
            camera.SwitchTab(PhotoUiFragment.CameraTab.Shared);
            Assert.That(camera.FindControl<Control>("GalleryView").Visible, Is.True);
            Assert.That(camera.FindControl<Control>("DeleteImageBtn").Visible, Is.False);
            var window = FindControls<SiliconGalleryWindow>(client.Resolve<IUserInterfaceManager>().RootControl).Single();
            window.Populate(new SiliconGalleryState([], true));
            Assert.That(shared.Visible || shared.Pressed, Is.False);
            Assert.That(camera.FindControl<Robust.Client.UserInterface.Controls.Button>("GalleryTabBtn").Pressed, Is.True);
            Assert.That(camera.FindControl<Control>("DeleteImageBtn").Visible, Is.True);
            window.Populate(state);
            Assert.That(shared.Visible, Is.True);
            Assert.That(shared.Pressed, Is.False);
            camera.SwitchTab(PhotoUiFragment.CameraTab.Camera);
            var shutter = client.System<PhotoOverlaySystem>();
            Assert.That(shutter.TryBeginCapture(), Is.True);
            Assert.That(shutter.TryBeginCapture(), Is.False);
            Assert.That(shutter.Remaining, Is.GreaterThan(System.TimeSpan.Zero));
            album!.SendMessage(new SiliconSnapshotMessage(new PhotoAim(99, 0), true));
            album.SendMessage(new SiliconSnapshotMessage(new PhotoAim(3, 0), true));
        });
        await pair.RunSeconds(0.2f);
        await server.WaitAssertion(() =>
            Assert.That(em.EntityQuery<MetaDataComponent>().Any(meta => meta.EntityPrototype?.ID == "PhotoFlashEffect"), Is.True));
        await pair.RunSeconds(0.3f);
        await server.WaitAssertion(() =>
        {
            var local = em.GetComponent<BorgPhotoAlbumComponent>(em.GetEntity(netBorg)).Photos.Single();
            var scene = em.System<PhotoStoreSystem>().Read(em.GetEntity(netBorg), local.Link);
            Assert.That(scene!.Value.Scene.ViewerOffset.Length(), Is.EqualTo(3f).Within(0.01f));
            var shared = em.GetComponent<BorgPhotoAlbumComponent>(brainB).Photos.Single().Link;
            Assert.That(shared.Id, Is.EqualTo(local.Link.Id));
            var store = em.System<PhotoStoreSystem>();
            Assert.That(store.CanRead(em.GetEntity(netBorg), shared), Is.True);
            Assert.That(store.CanPrint(brainB, shared), Is.True);
            Assert.That(store.CanPrint(brainA, shared), Is.False);
            Assert.That(store.CanPrint(borgA, shared), Is.False);
            Assert.That(store.CanPrint(borgB, shared), Is.True);
            Assert.That(store.CanPrint(borgB, local.Link), Is.False);
            Assert.That(store.PrinterGallery(borgB).Single().Link, Is.EqualTo(shared));
            Assert.That(store.PrinterGallery(em.GetEntity(netBorg)).Single().Link.Id, Is.EqualTo(local.Link.Id));
            Assert.That(em.HasComponent<BorgPhotoAlbumComponent>(brainA), Is.False);
            netBrain = em.GetNetEntity(brainB);
            players.SetAttachedEntity(players.Sessions.First(), brainB);
        });
        await pair.RunTicksSync(5);
        await server.WaitAssertion(() =>
            Assert.That(server.System<IntrinsicUISystem>().InteractUI(brainB, SiliconGalleryKey.Key), Is.True));
        await pair.RunSeconds(0.5f);
        PhotoSnapshot received = null;
        await client.WaitAssertion(() =>
        {
            var brain = client.EntMan.GetEntity(netBrain);
            var ui = client.System<SharedUserInterfaceSystem>();
            Assert.That(ui.TryGetUiState<SiliconGalleryState>(brain, SiliconGalleryKey.Key, out var state), Is.True);
            var photo = state!.Photos.Single();
            Assert.That(photo.Author, Is.Not.Empty);
            var gallery = FindControls<PhotoUiFragment>(client.Resolve<IUserInterfaceManager>().RootControl).Single();
            Assert.That(gallery.FindControl<Control>("CameraTabs").Visible, Is.True);
            Assert.That(gallery.FindControl<Control>("ZoomSlider").Visible, Is.False);
            Assert.That(gallery.FindControl<Control>("CameraView").Visible, Is.True);
            gallery.SwitchTab(PhotoUiFragment.CameraTab.Gallery);
            Assert.That(gallery.FindControl<Control>("GalleryView").Visible, Is.True);
            Assert.That(FindControls<PhotoItemControl>(gallery).Single().Link, Is.EqualTo(photo.Link));
            client.System<PhotoPreviewSystem>().Request(photo.Link, scene => received = scene);
        });
        await pair.RunSeconds(0.5f);
        await client.WaitAssertion(() =>
        {
            Assert.That(received, Is.Not.Null);
            var brain = client.EntMan.GetEntity(netBrain);
            var ui = client.System<SharedUserInterfaceSystem>();
            Assert.That(ui.TryGetOpenUi(brain, SiliconGalleryKey.Key, out var album), Is.True);
            Assert.That(ui.TryGetUiState<SiliconGalleryState>(brain, SiliconGalleryKey.Key, out var state), Is.True);
            album!.SendMessage(new SiliconDeletePhotoMessage(state!.Photos.Single().Link.Reference));
        });
        await pair.RunSeconds(0.5f);
        await server.WaitAssertion(() =>
        {
            Assert.That(em.GetComponent<BorgPhotoAlbumComponent>(brainB).Photos, Is.Empty);
            Assert.That(em.GetComponent<BorgPhotoAlbumComponent>(em.GetEntity(netBorg)).Photos, Has.Count.EqualTo(1));
            players.SetAttachedEntity(players.Sessions.First(), null);
        });
        await pair.CleanReturnAsync();
    }
}
