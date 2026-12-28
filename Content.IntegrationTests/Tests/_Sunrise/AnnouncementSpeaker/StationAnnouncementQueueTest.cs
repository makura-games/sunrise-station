#nullable enable
using System.Collections.Generic;
using Content.IntegrationTests.Fixtures;
using Content.Server._Sunrise.AnnouncementSpeaker;
using Content.Server.GameTicking;
using Content.Server.Station.Systems;
using Content.Shared.CCVar;
using Content.Shared.GameTicking;
using Content.Shared._Sunrise.AnnouncementSpeaker;
using Content.Shared._Sunrise.AnnouncementSpeaker.Components;
using Content.Shared._Sunrise.AnnouncementSpeaker.Events;
using Content.Shared._Sunrise.SunriseCCVars;
using Content.Shared.AlertLevel;
using Content.Shared.Station.Components;
using Robust.Shared.Audio;
using Robust.Shared.GameObjects;
using Robust.Shared.Player;

namespace Content.IntegrationTests.Tests._Sunrise.AnnouncementSpeaker;

public sealed partial class AnnouncementReceiverTestSystem : EntitySystem
{
    public List<PlayStationAnnouncementEvent>? Received;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<PlayStationAnnouncementEvent>(ev => Received?.Add(ev));
    }
}

[TestFixture]
public sealed class StationAnnouncementQueueTest : GameTest
{
    public override PoolSettings PoolSettings => new() { InLobby = true, Dirty = true };

    private readonly List<PlayStationAnnouncementEvent> _received = new();

    private bool _oldTts;
    private bool _oldGridFill;

    [SetUp]
    public void SaveSettings()
    {
        _oldTts = Server.CfgMan.GetCVar(SunriseCCVars.TTSEnabled);
        _oldGridFill = Server.CfgMan.GetCVar(CCVars.GridFill);
    }

    [TearDown]
    public async Task RestoreSettings()
    {
        await Client.WaitPost(() => Client.System<AnnouncementReceiverTestSystem>().Received = null);
        await Server.WaitPost(() =>
        {
            Server.CfgMan.SetCVar(SunriseCCVars.TTSEnabled, _oldTts);
            Server.CfgMan.SetCVar(CCVars.GridFill, _oldGridFill);
        });
    }

    private async Task<EntityUid> MakeStation()
    {
        var map = await Pair.CreateTestMap();
        var station = map.Grid.Owner;
        await Client.WaitPost(() => Client.System<AnnouncementReceiverTestSystem>().Received = _received);
        await Server.WaitPost(() =>
        {
            SEntMan.EnsureComponent<StationDataComponent>(station);
            Server.System<StationSystem>().AddGridToStation(station, station);
            var speaker = SEntMan.SpawnEntity(null, map.GridCoords);
            SEntMan.AddComponent<AnnouncementSpeakerComponent>(speaker).RequiresPower = false;
            Server.PlayerMan.SetAttachedEntity(ServerSession!, SEntMan.SpawnEntity("MobObserver", map.GridCoords));
        });
        await Pair.RunTicksSync(5);
        return station;
    }

    [Test]
    public async Task EpsilonSurvivesEndRoundInSameTick()
    {
        Server.CfgMan.SetCVar(CCVars.GridFill, true);
        Server.CfgMan.SetCVar(SunriseCCVars.TTSEnabled, false);
        await Pair.WaitClientCommand("toggleready True");
        await Pair.WaitCommand("setgamepreset Greenshift 9999");
        await Pair.WaitCommand("startround");
        await Pair.RunTicksSync(10);

        var ticker = Server.System<GameTicker>();
        Assert.That(ticker.RunLevel, Is.EqualTo(GameRunLevel.InRound));
        var station = await MakeStation();
        await Server.WaitPost(() =>
        {
            var alert = SEntMan.EnsureComponent<AlertLevelComponent>(station);
            Server.System<AlertLevelSystem>().SetLevel((station, alert), "Epsilon", force: true);
            ticker.EndRound();
        });
        await Pair.RunTicksSync(5);
        Assert.That(ticker.RunLevel, Is.EqualTo(GameRunLevel.PostRound));
        Assert.That(_received.Exists(ev => ev.Signal is ResolvedPathSpecifier path &&
            path.Path.ToString() == "/Audio/Misc/epsilon.ogg"), Is.True);
    }

    [Test]
    public async Task RedAlertPrecedesAccessNoticeWithoutTts()
    {
        var station = await MakeStation();
        await Server.WaitPost(() =>
        {
            Server.CfgMan.SetCVar(SunriseCCVars.TTSEnabled, false);
            var alert = SEntMan.EnsureComponent<AlertLevelComponent>(station);
            Server.System<AlertLevelSystem>().SetLevel((station, alert), "Red", force: true);
        });
        await Pair.RunTicksSync(5);
        Assert.That(_received, Has.Count.EqualTo(1));
        Assert.That(_received[0].Signal, Is.TypeOf<ResolvedPathSpecifier>());
        Assert.That(((ResolvedPathSpecifier) _received[0].Signal!).Path.ToString(), Is.EqualTo("/Audio/Misc/redalert.ogg"));
        Assert.That(_received[0].Speech, Is.Null);
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task PendingSpeechDoesNotDelaySignalOrLetNextAnnouncementPass(bool success)
    {
        var station = await MakeStation();
        var speech = new TaskCompletionSource<byte[]?>();
        var signal = new SoundPathSpecifier("/Audio/_Sunrise/Announcements/announce_dig.ogg")
        {
            Params = AudioParams.Default.WithPitchScale(4f),
        };

        await Server.WaitPost(() =>
        {
            Server.CfgMan.SetCVar(SunriseCCVars.TTSEnabled, true);
            var system = Server.System<AnnouncementSpeakerSystem>();
            system.Enqueue([station], signal, speech.Task, Filter.SinglePlayer(ServerSession!));
            system.DispatchAnnouncementToSpeakers(station, "", signal, playTts: false);
        });
        await Pair.RunTicksSync(90);
        Assert.That(_received, Has.Count.EqualTo(1));
        Assert.That(_received[0].Signal, Is.Not.Null);
        Assert.That(_received[0].Speech, Is.Null);

        var data = success ? StationAnnouncementWave.EncodeMonoWave(new short[800], 8000) : null;
        speech.SetResult(data);
        await Pair.RunTicksSync(35);
        Assert.That(_received, Has.Count.EqualTo(success ? 3 : 2));
        if (success)
        {
            Assert.That(_received[1].Speech, Is.EqualTo(data));
            Assert.That(_received[1].Signal, Is.Null);
        }
        Assert.That(_received[^1].Signal, Is.Not.Null);
    }

    [Test]
    public async Task ExcludedSessionDoesNotReceiveSignal()
    {
        var station = await MakeStation();
        await Server.WaitPost(() =>
        {
            var system = Server.System<AnnouncementSpeakerSystem>();
            var signal = new SoundPathSpecifier("/Audio/_Sunrise/Announcements/announce_dig.ogg");
            system.Enqueue([station], new SoundPathSpecifier("/Audio/Misc/redalert.ogg"),
                Task.FromResult<byte[]?>(null), Filter.Empty());
            system.DispatchAnnouncementToSpeakers(station, "", signal, playTts: false, recipients: Filter.SinglePlayer(ServerSession!));
        });
        await Pair.RunTicksSync(5);
        Assert.That(_received, Has.Count.EqualTo(1));
        Assert.That(((ResolvedPathSpecifier) _received[0].Signal!).Path.ToString(),
            Is.EqualTo("/Audio/_Sunrise/Announcements/announce_dig.ogg"));
    }
}
