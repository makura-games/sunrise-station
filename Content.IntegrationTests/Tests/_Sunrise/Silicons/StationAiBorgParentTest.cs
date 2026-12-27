using Content.Client.UserInterface.Controls;
using Content.Client._Sunrise.Silicons;
using Content.Server.Research.Systems;
using Content.Server.Silicons.Laws;
using Content.Server.Station.Systems;
using Content.Server._Sunrise.Silicons.Laws.Components;
using Content.Server._Sunrise.Silicons;
using Content.Shared.ActionBlocker;
using Content.Shared.DeviceNetwork.Components;
using Content.Shared.Emag.Components;
using Content.Shared.Emag.Systems;
using Content.Shared.Lock;
using Content.Shared.Maps;
using Content.Shared.Mobs.Systems;
using Content.Shared.Mobs;
using Content.Shared.Movement.Components;
using Content.Shared.Pinpointer;
using Content.Shared.Robotics.Components;
using Content.Shared.Robotics;
using Content.Shared.Silicons.Borgs.Components;
using Content.Shared.Silicons.Laws.Components;
using Content.Shared.Silicons.Laws;
using Content.Shared.Silicons.StationAi;
using Content.Shared.Station.Components;
using Content.Shared.UserInterface;
using Content.Shared.Wires;
using Content.Shared._Sunrise.Silicons;
using Robust.Client.UserInterface;
using Robust.Server.Player;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Map.Components;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace Content.IntegrationTests.Tests._Sunrise.Silicons;

[TestFixture]
public sealed class StationAiBorgParentTest
{
    [TestPrototypes]
    private const string Prototypes = """
        - type: entity
          parent: ComputerRoboticsControl
          id: SunriseTestBorgControlConsole
          components:
          - type: RoboticsConsole
            allowBorgControl: true
        """;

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
            EnsureFloor(server.System<SharedMapSystem>(),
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
            Assert.That(parents.ShouldHighlightMessage("Binary", brain, borg), Is.True);
            Assert.That(parents.ShouldHighlightMessage("Binary", second, borg), Is.False);
            Assert.That(parents.ShouldHighlightMessage("Common", brain, borg), Is.False);
            laws.SetLaws([new SiliconLaw { LawString = "Integration test", Order = 1 }], brain);
        });

        await pair.RunSeconds(1.2f);
        await server.WaitAssertion(() =>
        {
            Assert.That(laws.GetLaws(borg).Laws.Single().LawString, Is.EqualTo("Integration test"));
            Assert.That(laws.GetLaws(borg).Laws, Is.Not.SameAs(laws.GetLaws(brain).Laws));
            Assert.That(laws.GetLaws(other).Laws[0].LawString, Is.Not.EqualTo("Integration test"));
            Assert.That(nav.GetBorgs(brain).Single().Status!.Value.Charge, Is.Positive);
            Assert.That(nav.CanTrack((second, null), borg, true), Is.False);
            var blocker = server.System<ActionBlockerSystem>();
            Assert.That(blocker.CanMove(borg), Is.True);
            foreach (var command in Enum.GetValues<BorgCommand>())
                Assert.That(nav.TryCommand((second, null), borg, command), Is.False);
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
            Assert.That(control.AllowBorgControl, Is.False);
            Assert.That(robotics.TryLockBorg((console, control), brain, address), Is.False);
            Assert.That(em.HasComponent<BorgLockdownComponent>(borg), Is.False);

            // Проверяем отдельно консоль с явно разрешённым управлением шасси.
            console = em.SpawnEntity("SunriseTestBorgControlConsole", At(3));
            control = em.GetComponent<RoboticsConsoleComponent>(console);
            em.EventBus.RaiseLocalEvent(console, ref packet);
            server.System<LockSystem>().Unlock(console, null);
            Assert.That(robotics.TryLockBorg((console, control), second, address), Is.False);
            Assert.That(robotics.TryLockBorg((console, control), brain, address), Is.True);
            Assert.That(em.HasComponent<BorgLockdownComponent>(borg), Is.True);
            Assert.That(robotics.TryLockBorg((console, control), brain, address), Is.True);
            Assert.That(em.HasComponent<BorgLockdownComponent>(borg), Is.False);
            Assert.That(blocker.CanMove(borg), Is.True);

            // Для проверки приказа оператора используем консоль со свободным доступом.
            em.RemoveComponent<LockComponent>(console);
            var operatorUid = em.SpawnEntity("MobHuman", At(3));
            var otherAddress = em.GetComponent<DeviceNetworkComponent>(other).Address;
            var otherData = new CyborgControlData(null, "test", "test", 1, 1, 0, false, false)
            {
                Chassis = em.GetNetEntity(other),
                Timeout = TimeSpan.MaxValue,
            };
            var otherPacket = new Content.Shared.DeviceNetwork.Events.DeviceNetworkPacketEvent<RoboticsCyborgDataPayload>(
                0, null, 0, otherAddress, (other, em.GetComponent<DeviceNetworkComponent>(other)),
                new RoboticsCyborgDataPayload { Data = otherData });
            em.EventBus.RaiseLocalEvent(console, ref otherPacket);
            Assert.That(robotics.TryLockBorg((console, control), operatorUid, otherAddress), Is.True);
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
            Assert.That(nav.TryCommand((brain, null), borg, BorgCommand.Lock), Is.True);
            var slot = containers.GetContainer(core, StationAiCoreComponent.Container);
            containers.Remove(brain, slot, force: true);
            var card = em.SpawnEntity("Intellicard", At(1));
            Assert.That(containers.Insert(brain, containers.GetContainer(card, StationAiCoreComponent.Container)), Is.True);
            Assert.That(nav.CanCommand((brain, null), borg, BorgCommand.Destroy), Is.False);
            Assert.That(parents.ResolveParent(borg), Is.Null);
            Assert.That(parents.SameNetwork(brain, borg), Is.False);
            Assert.That(laws.GetLaws(borg).Laws.Single().LawString, Is.EqualTo("Integration test"));
        });
        await pair.RunSeconds(1.2f);
        await server.WaitAssertion(() =>
        {
            Assert.That(em.HasComponent<StationAiTrackingComponent>(brain), Is.False);
            Assert.That(server.System<ActionBlockerSystem>().CanMove(borg), Is.True);
            var slot = containers.GetContainer(core, StationAiCoreComponent.Container);
            Assert.That(containers.Insert(brain, slot), Is.True);
            Assert.That(parents.ResolveParent(borg), Is.EqualTo(brain));
        });
        await pair.RunSeconds(1.2f);
        await server.WaitAssertion(() =>
        {
            Assert.That(nav.TryCommand((brain, null), borg, BorgCommand.Lock), Is.True);
            server.System<MobStateSystem>().ChangeMobState(brain, MobState.Dead);
            server.System<MobStateSystem>().ChangeMobState(second, MobState.Dead);
            Assert.That(parents.ResolveParent(borg), Is.Null);
            Assert.That(parents.IsLinked(borg, brain), Is.False);
        });
        await pair.RunSeconds(1.2f);
        await server.WaitAssertion(() =>
        {
            Assert.That(em.HasComponent<BorgLockdownComponent>(borg), Is.False);
            Assert.That(parents.ResolveParent(other), Is.Null);
            Assert.That(em.HasComponent<BorgLockdownComponent>(other), Is.True);
            Assert.That(server.System<ActionBlockerSystem>().CanMove(borg), Is.True);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task TrackingStopsAtMapBoundary()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var home = await pair.CreateTestMap();
        var away = await pair.CreateTestMap();
        var containers = server.System<SharedContainerSystem>();
        var nav = server.System<StationAiNavigationSystem>();
        var transform = server.System<SharedTransformSystem>();
        EntityUid brain = default, borg = default, core = default, eye = default;
        await server.WaitAssertion(() =>
        {
            core = em.SpawnEntity("PlayerStationAiEmpty", home.GridCoords);
            brain = em.SpawnEntity("StationAiBrain", home.GridCoords);
            em.RemoveComponent<InputMoverComponent>(brain);
            Assert.That(containers.Insert(brain, containers.GetContainer(core, StationAiCoreComponent.Container)), Is.True);
            borg = em.SpawnEntity("PlayerBorgBattery", home.GridCoords);
        });
        await pair.RunSeconds(1.2f);
        await server.WaitAssertion(() =>
        {
            Assert.That(nav.TryTrack((brain, null), borg), Is.True);
            eye = em.GetComponent<StationAiCoreComponent>(core).RemoteEntity!.Value;
            transform.SetCoordinates(borg, away.GridCoords);
        });
        await pair.RunTicksSync(3);
        await server.WaitAssertion(() =>
        {
            Assert.That(em.HasComponent<StationAiTrackingComponent>(brain), Is.False);
            Assert.That(em.GetComponent<TransformComponent>(eye).MapID, Is.EqualTo(em.GetComponent<TransformComponent>(core).MapID));
            Assert.That(transform.GetWorldPosition(eye), Is.EqualTo(transform.GetWorldPosition(core)));
            Assert.That(nav.CanJump((brain, null), borg, true), Is.False);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task BorgStatusMatchesCommandAndCameraAccess()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        var nav = server.System<StationAiNavigationSystem>();
        var containers = server.System<SharedContainerSystem>();
        var players = server.ResolveDependency<IPlayerManager>();
        EntityUid brain = default, borg = default, empty = default, contained = default, dead = default;

        BorgTelemetry Status(EntityUid uid) =>
            nav.GetBorgs(brain).Single(d => d.Target == em.GetNetEntity(uid)).Status!.Value;

        await server.WaitAssertion(() =>
        {
            EnsureFloor(server.System<SharedMapSystem>(), server.ResolveDependency<ITileDefinitionManager>(),
                map.Grid, map.GridCoords, 5);
            EntityCoordinates At(int x) => map.GridCoords.Offset(new Vector2(x, 0));
            var core = em.SpawnEntity("PlayerStationAiEmpty", At(0));
            brain = em.SpawnEntity("StationAiBrain", At(0));
            em.RemoveComponent<InputMoverComponent>(brain);
            Assert.That(containers.Insert(brain, containers.GetContainer(core, StationAiCoreComponent.Container)), Is.True);

            borg = em.SpawnEntity("PlayerBorgBattery", At(1));
            players.SetAttachedEntity(players.Sessions.First(), borg);
            em.EnsureComponent<EmaggedComponent>(borg).EmagType = EmagType.Interaction;
            empty = em.SpawnEntity("BorgChassisSelectable", At(2));
            var mmi = em.SpawnEntity("MMI", At(2));
            Assert.That(containers.Insert(mmi, em.GetComponent<BorgChassisComponent>(empty).BrainContainer), Is.True);
            contained = em.SpawnEntity("PlayerBorgBattery", At(3));
            var box = em.SpawnEntity(null, At(3));
            Assert.That(containers.Insert(contained, containers.EnsureContainer<Container>(box, "test")), Is.True);
            dead = em.SpawnEntity("PlayerBorgBattery", At(4));
            server.System<MobStateSystem>().ChangeMobState(dead, MobState.Dead);
        });
        await pair.RunSeconds(1.2f);
        await server.WaitAssertion(() =>
        {
            foreach (var target in new[] { dead, contained })
            {
                var status = Status(target);
                Assert.That(status.CanJump, Is.False);
                Assert.That(status.CanTrack, Is.False);
                Assert.That(nav.CanJump((brain, null), target, true), Is.False);
                Assert.That(nav.CanTrack((brain, null), target, true), Is.False);
            }

            Assert.That(Status(empty).HasBrain, Is.False);
            Assert.That(Status(empty).CanDisable, Is.False);
            Assert.That(nav.TryCommand((brain, null), empty, BorgCommand.Disable), Is.False);
            var active = Status(borg);
            Assert.That(active.HasBrain && active.Online && active.CanTrack && active.CanJump, Is.True);
            Assert.That(nav.TryTrack((brain, null), borg), Is.True);
            Assert.That(nav.TryCommand((brain, null), borg, BorgCommand.Disable), Is.True);
        });
        await pair.RunSeconds(6.5f);
        await server.WaitAssertion(() =>
        {
            Assert.That(em.GetComponent<BorgTransponderComponent>(borg).FakeDisabled, Is.True);
            Assert.That(em.GetComponent<BorgChassisComponent>(borg).BrainEntity, Is.Not.Null);
            var status = Status(borg);
            Assert.That(status.HasBrain, Is.False);
            Assert.That(status.Online, Is.False);
            Assert.That(status.CanDisable, Is.False);
            Assert.That(status.CanTrack, Is.False);
            Assert.That(nav.CanTrack((brain, null), borg, true), Is.False);
            Assert.That(em.HasComponent<StationAiTrackingComponent>(brain), Is.False);
            players.SetAttachedEntity(players.Sessions.First(), null);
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
            EnsureFloor(server.System<SharedMapSystem>(),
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
            netBrain = em.GetNetEntity(brainA);
            players.SetAttachedEntity(players.Sessions.First(), brainA);
        });

        // Клиент должен получить управление ИИ до открытия его интерфейсов.
        await pair.RunTicksSync(5);
        await server.WaitAssertion(() =>
        {
            Assert.That(server.System<IntrinsicUISystem>().InteractUI(brainA, StationAiNavigationKey.Key), Is.True);
            Assert.That(server.System<IntrinsicUISystem>().InteractUI(brainA, StationAiBorgsKey.Key), Is.True);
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

            var card = FindControls<BorgCard>(window).Single();
            var jump = card.FindControl<Robust.Client.UserInterface.Controls.Button>("Jump");
            var track = card.FindControl<Robust.Client.UserInterface.Controls.Button>("Track");
            Assert.That(jump.Disabled || track.Disabled, Is.False);
            card.Populate("test", borgsState.Destinations.Single().Status!.Value with
                { CanJump = false, CanTrack = false }, false, false);
            Assert.That(jump.Disabled && track.Disabled, Is.True);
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
            Assert.That(server.System<SharedUserInterfaceSystem>().TryGetUiState<SiliconLawBuiState>(
                late, SiliconLawsUiKey.Key, out var state), Is.True);
            Assert.That(state!.ParentAi, Is.EqualTo(em.GetComponent<MetaDataComponent>(brainB).EntityName));
            players.SetAttachedEntity(players.Sessions.First(), null);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task EmagStealthLockdownAndResetWork()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var parents = server.System<StationAiBorgParentSystem>();
        var navigation = server.System<StationAiNavigationSystem>();
        var laws = server.System<SiliconLawSystem>();
        var emagSys = server.System<EmagSystem>();
        var blocker = server.System<ActionBlockerSystem>();
        var containers = server.System<SharedContainerSystem>();
        var map = await pair.CreateTestMap();
        EntityUid core = default, brain = default, borg = default, user = default, emag = default, multitool = default;
        var stunWait = 0f;

        await server.WaitAssertion(() =>
        {
            EnsureFloor(server.System<SharedMapSystem>(),
                server.ResolveDependency<ITileDefinitionManager>(), map.Grid, map.GridCoords, 6);
            core = em.SpawnEntity("PlayerStationAiEmpty", map.GridCoords);
            brain = em.SpawnEntity("StationAiBrain", map.GridCoords);
            em.RemoveComponent<InputMoverComponent>(brain);
            Assert.That(containers.Insert(brain, containers.GetContainer(core, StationAiCoreComponent.Container)), Is.True);

            borg = em.SpawnEntity("PlayerBorgBattery", map.GridCoords);
            user = em.SpawnEntity("MobHuman", map.GridCoords);
            emag = em.SpawnEntity("Emag", map.GridCoords);
            multitool = em.SpawnEntity("Multitool", map.GridCoords);
            stunWait = (float) em.GetComponent<EmagSiliconLawComponent>(borg).StunTime.TotalSeconds + 0.5f;

            Assert.That(parents.ResolveParent(borg), Is.EqualTo(brain));
            Assert.That(parents.SameNetwork(borg, brain), Is.True);
            Assert.That(parents.SameNetwork(brain, borg), Is.True);

            // Блокируем борга до взлома.
            Assert.That(navigation.TryCommand((brain, null), borg, BorgCommand.Lock), Is.True);
            Assert.That(em.HasComponent<BorgLockdownComponent>(borg), Is.True);
            Assert.That(blocker.CanMove(borg), Is.False);

            // Взлом снимает реальный лок, но оставляет фейковый статус для ИИ.
            server.System<LockSystem>().Unlock(borg, null);
            var panel = em.GetComponent<WiresPanelComponent>(borg);
            Assert.That(server.System<SharedWiresSystem>().TogglePanel(borg, panel, true, user), Is.True);
            Assert.That(emagSys.TryEmagEffect(emag, user, borg), Is.True);
            Assert.That(em.HasComponent<EmaggedComponent>(borg), Is.True);
            Assert.That(em.HasComponent<BlockLawChangeComponent>(borg), Is.True);
            Assert.That(em.HasComponent<BorgLockdownComponent>(borg), Is.False);

            var transponder = em.GetComponent<BorgTransponderComponent>(borg);
            Assert.That(transponder.FakeLocked, Is.True);
            Assert.That(parents.IsLinked(borg, brain), Is.True);
            Assert.That(navigation.GetBorgs(brain).Any(d => d.Target == em.GetNetEntity(borg) && d.Status?.Locked == true), Is.True);

            // Подсветка бинарного чата пропадает только у взломанного борга; ИИ разницы не видит.
            Assert.That(parents.SameNetwork(borg, brain), Is.False);
            Assert.That(parents.SameNetwork(brain, borg), Is.True);
        });

        // Ждём окончания штатного стана от ЭМАГа, чтобы проверить, что реального лока больше нет.
        await pair.RunSeconds(stunWait);

        await server.WaitAssertion(() =>
        {
            var transponder = em.GetComponent<BorgTransponderComponent>(borg);
            Assert.That(blocker.CanMove(borg), Is.True);

            // Повторные Lock/Release от ИИ меняют только FakeLocked.
            Assert.That(navigation.TryCommand((brain, null), borg, BorgCommand.Release), Is.True);
            Assert.That(transponder.FakeLocked, Is.False);
            Assert.That(navigation.TryCommand((brain, null), borg, BorgCommand.Lock), Is.True);
            Assert.That(transponder.FakeLocked, Is.True);
            Assert.That(em.HasComponent<BorgLockdownComponent>(borg), Is.False);
            Assert.That(blocker.CanMove(borg), Is.True);

            // BlockLawChange блокирует ионный шторм даже без EmaggedComponent.
            var guarded = em.SpawnEntity("PlayerBorgBattery", map.GridCoords);
            em.EnsureComponent<BlockLawChangeComponent>(guarded);
            var originalLaws = laws.GetLaws(guarded).Laws.Select(l => l.LawString).ToList();
            var storm = new IonStormLawsEvent(new SiliconLawset
            {
                Laws = [new SiliconLaw { LawString = "storm-law", Order = 1 }],
            });
            em.EventBus.RaiseLocalEvent(guarded, ref storm);
            Assert.That(laws.GetLaws(guarded).Laws.Select(l => l.LawString), Is.EqualTo(originalLaws));

            // Сброс прошивки возвращает борга на сторону станции и синхронизирует законы с ИИ.
            Assert.That(parents.CanResetBorg(borg, user, multitool), Is.True);
            var aiLaws = laws.GetLaws(brain);
            aiLaws.Laws.Add(new SiliconLaw { LawString = "custom-ai-law", Order = 99 });
            parents.DoResetBorg(borg, user);

            Assert.That(em.HasComponent<EmaggedComponent>(borg), Is.False);
            Assert.That(em.HasComponent<BlockLawChangeComponent>(borg), Is.False);
            Assert.That(em.GetComponent<SiliconLawProviderComponent>(borg).Subverted, Is.False);
            Assert.That(transponder.FakeLocked, Is.False);
            Assert.That(parents.SameNetwork(borg, brain), Is.True);
            Assert.That(laws.GetLaws(borg).Laws.Any(l => l.LawString == "custom-ai-law"), Is.True);
        });

        await pair.CleanReturnAsync();
    }

    private static void EnsureFloor(
        SharedMapSystem maps,
        ITileDefinitionManager tiles,
        Entity<MapGridComponent> grid,
        EntityCoordinates center,
        int radius)
    {
        var tile = new Tile(tiles["FloorSteel"].TileId);
        var origin = maps.CoordinatesToTile(grid.Owner, grid.Comp, center);
        for (var x = -radius; x <= radius; x++)
        {
            for (var y = -radius; y <= radius; y++)
            {
                maps.SetTile(grid.Owner, grid.Comp, origin + new Vector2i(x, y), tile);
            }
        }
    }
}
