#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Client._Sunrise.Missions.UI;
using Content.Client.UserInterface.Controls;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server._Sunrise.Missions.Components;
using Content.Shared._Sunrise.Missions;
using Content.Shared.Access;
using Content.Shared.Access.Components;
using Content.Shared.Access.Systems;
using Robust.Client.UserInterface;
using Robust.Server.GameObjects;
using Robust.Shared.GameObjects;
using Robust.Shared.Input;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Sunrise.Missions;

/// <summary>
/// Доска миссий глазами игрока: что показывает окно и каким нажатиям верит сервер.
/// </summary>
[TestOf(typeof(StationMissionConsoleWindow))]
public sealed class StationMissionConsoleTest : MissionFixture
{
    private const string BoardStation = "SunriseStationMissionConsoleTestStation";
    private const string Short = "SunriseStationMissionConsoleTestShort";
    private const string Long = "SunriseStationMissionConsoleTestLong";
    private const string Hidden = "SunriseStationMissionConsoleTestHidden";

    private static readonly ProtoId<AccessLevelPrototype>[] CargoAccess = { "Cargo" };

    [TestPrototypes]
    private static readonly string Prototypes = $@"
- type: stationMission
  id: {Short}
  {Texts}
  timeLimit: 10m
  targets:
  - poi: {Poi}
    marker: {Text}

- type: stationMission
  id: {Long}
  {Texts}
  targets:
  - poi: {Poi}
    count: 2
    marker: {Text}
  participantTickets: 100

- type: stationMission
  id: {Hidden}
  {Texts}
  targets:
  - poi: {Poi}
    marker: {Text}

- type: entity
  id: {BoardStation}
  parent: {PlainStation}
  components:
  - type: StationMissions
    missions: [ {Short}, {Long} ]
    offerInterval: 0
";

    [SidedDependency(Side.Client)] private readonly IUserInterfaceManager _clientUi = default!;
    [SidedDependency(Side.Server)] private readonly SharedAccessSystem _access = default!;
    [SidedDependency(Side.Server)] private readonly UserInterfaceSystem _ui = default!;

    public override PoolSettings PoolSettings => new() { Connected = true };

    [Test]
    public async Task OnlyAccessOpensTheWayToAMission()
    {
        var (station, _, player) = await OpenBoard();

        var offers = await GetEntries();
        Assert.That(offers.Select(entry => entry.Mission), Is.EquivalentTo(new[] { Short, Long }));
        Assert.That(offers.Select(entry => entry.CanAccept), Is.All.True);

        await PressAccept(Long);
        await Server.WaitAssertion(() =>
        {
            Assert.That(
                SEntMan.HasComponent<ActiveStationMissionComponent>(station),
                Is.False,
                "Accepted without access");
            GiveAccess(player);
        });

        await PressAccept(Long);
        await Server.WaitAssertion(() =>
            Assert.That(SComp<ActiveStationMissionComponent>(station).Mission.Id, Is.EqualTo(Long)));

        var running = (await GetEntries()).Single();
        Assert.That(running.Mission, Is.EqualTo(Long));
        Assert.That(running.CanAccept, Is.False, "The board offers a mission that is already running");
    }

    [Test]
    public async Task ForgedMessagesAreRefused()
    {
        var (station, board, player) = await OpenBoard();
        await Server.WaitPost(() => GiveAccess(player));

        // Клиент может прислать что угодно: миссию, которой нет на этой доске, и миссию, которой нет вовсе.
        await SendAccept(board, Hidden);
        await SendAccept(board, "SunriseStationMissionConsoleTestUnknown");
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.HasComponent<ActiveStationMissionComponent>(station), Is.False);
            Assert.That(station.Comp.Offers, Has.Count.EqualTo(2));
        });

        await SendAccept(board, Short);
        await Server.WaitAssertion(() =>
            Assert.That(SComp<ActiveStationMissionComponent>(station).Mission.Id, Is.EqualTo(Short)));
    }

    /// <summary>
    /// Создаёт станцию с доской, на которой висят обе миссии, и открывает эту доску игроку.
    /// </summary>
    private async Task<(Entity<StationMissionsComponent> Station, EntityUid Board, EntityUid Player)> OpenBoard()
    {
        Entity<StationMissionsComponent> station = default;
        EntityUid board = default;
        EntityUid player = default;

        await Server.WaitAssertion(() =>
        {
            station = SEntity<StationMissionsComponent>(CreateStation(BoardStation, out _));
            board = SSpawnAtPosition(Board, OnHull(station, 2, 2));
            player = SSpawnAtPosition(Mob, OnHull(station, 2, 1));
            Server.PlayerMan.SetAttachedEntity(ServerSession!, player);
        });
        await WaitForOffer(station, Short);
        await WaitForOffer(station, Long);
        await RunUntilSynced();

        await Server.WaitAssertion(() =>
            Assert.That(_ui.TryOpenUi(board, StationMissionConsoleUiKey.Key, player), Is.True));
        await RunTicksSync(10);

        return (station, board, player);
    }

    private void GiveAccess(EntityUid player)
    {
        SEntMan.EnsureComponent<AccessComponent>(player);
        Assert.That(_access.TrySetTags(player, CargoAccess), Is.True);
    }

    private async Task<List<StationMissionEntry>> GetEntries()
    {
        List<StationMissionEntry> entries = new();
        await Client.WaitAssertion(() =>
        {
            var window = _clientUi.WindowRoot.Children.OfType<StationMissionConsoleWindow>().Single();
            entries = Find<StationMissionEntry>(window).ToList();
        });

        return entries;
    }

    /// <summary>
    /// Нажимает кнопку миссии и подтверждает выбор вторым нажатием.
    /// </summary>
    private async Task PressAccept(string mission)
    {
        var entries = await GetEntries();
        var button = Find<ConfirmButton>(entries.Single(entry => entry.Mission == mission)).Single();

        await Click(button);

        // Кнопка не принимает подтверждение сразу, чтобы двойной щелчок ничего не решал.
        await RunSeconds(1);
        await Click(button);
        await RunTicksSync(10);
    }

    private async Task Click(Control control)
    {
        var pointer = new ScreenCoordinates(control.GlobalPixelPosition + control.PixelSize / 2, default);
        foreach (var state in new[] { BoundKeyState.Down, BoundKeyState.Up })
        {
            await Client.DoGuiEvent(control,
                new GUIBoundKeyEventArgs(EngineKeyFunctions.UIClick, state, pointer, false, default, default));
        }
    }

    private async Task SendAccept(EntityUid board, string mission)
    {
        await Client.WaitPost(() =>
        {
            var open = CComp<UserInterfaceComponent>(ToClientUid(board)).ClientOpenInterfaces;
            open[StationMissionConsoleUiKey.Key].SendMessage(new StationMissionAcceptMessage(mission));
        });
        await RunTicksSync(10);
    }

    private static IEnumerable<T> Find<T>(Control parent) where T : Control
    {
        foreach (var child in parent.Children)
        {
            if (child is T found)
                yield return found;

            foreach (var inner in Find<T>(child))
            {
                yield return inner;
            }
        }
    }
}
