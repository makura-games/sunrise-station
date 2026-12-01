using System;
using System.Collections.Generic;
using System.IO;
using Content.Server.GameTicking;
using Content.Shared._Sunrise.TTS;
using Robust.Shared.ContentPack;
using Robust.Shared.GameObjects;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using Content.Server._Sunrise.TTS;
using Content.Server.Chat.Systems;
using Content.Shared._Sunrise.SunriseCCVars;
using Robust.Shared.Configuration;

namespace Content.IntegrationTests.Tests._Sunrise.ClockworkCult;

[TestFixture]
public sealed class ClockworkAnnouncementsTest
{
    [TestCase(false, "enabled")]
    [TestCase(true, "enabled")]
    [TestCase(false, "disabled")]
    [TestCase(true, "disabled")]
    [TestCase(false, "removed")]
    [TestCase(true, "roundChanged")]
    public async Task SpeakersRevalidateAfterSynthesis(bool allStations, string scenario)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings
        {
            Dirty = true,
            DummyTicker = scenario != "roundChanged",
            InLobby = scenario == "roundChanged",
        });
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        var config = server.ResolveDependency<IConfigurationManager>();
        var manager = server.ResolveDependency<TTSManager>();
        var field = typeof(TTSManager).GetField("_httpClient", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var originalClient = (HttpClient) field.GetValue(manager)!;
        var originalUrl = config.GetCVar(SunriseCCVars.TTSApiUrl);
        var originalEnabled = config.GetCVar(SunriseCCVars.TTSEnabled);
        using var handler = new DeferredSynthesisHandler();
        using var transport = new HttpClient(handler);
        EntityUid station = default, speaker = default;
        var system = server.System<Content.Server._Sunrise.AnnouncementSpeaker.AnnouncementSpeakerSystem>();
        try
        {
            await server.WaitPost(() =>
            {
                field.SetValue(manager, transport);
                config.SetCVar(SunriseCCVars.TTSApiUrl, "https://tts.invalid/");
                config.SetCVar(SunriseCCVars.TTSEnabled, true);
                station = em.SpawnEntity(null, map.GridCoords);
                var data = em.EnsureComponent<Content.Shared.Station.Components.StationDataComponent>(station);
                server.System<Content.Server.Station.Systems.StationSystem>().AddGridToStation(station,
                    em.GetComponent<TransformComponent>(station).GridUid!.Value);
                speaker = em.SpawnEntity(null, map.GridCoords);
                em.EnsureComponent<Content.Shared._Sunrise.AnnouncementSpeaker.Components.AnnouncementSpeakerComponent>(speaker).RequiresPower = false;
                if (allStations)
                    system.DispatchAnnouncementToAllStations("pending speakers", announceVoice: "Sentrybot");
                else
                    system.DispatchAnnouncementToSpeakers(station, "pending speaker", announceVoice: "Sentrybot");
            });
            await server.WaitAssertion(() => Assert.That(handler.Requests, Is.EqualTo(1)));
            await server.WaitPost(() =>
            {
                if (scenario == "disabled")
                    em.GetComponent<Content.Shared._Sunrise.AnnouncementSpeaker.Components.AnnouncementSpeakerComponent>(speaker).Enabled = false;
                if (scenario == "removed")
                    em.DeleteEntity(station);
                if (scenario == "roundChanged")
                    server.System<GameTicker>().RestartRound();
                using var stream = server.ResolveDependency<IResourceManager>().ContentFileRead("/Audio/Effects/beep1.ogg");
                using var bytes = new MemoryStream();
                stream.CopyTo(bytes);
                handler.Complete(bytes.ToArray());
            });
            await pair.RunTicksSync(2);
            await server.WaitAssertion(() =>
            {
                var playing = (bool) system.GetType().GetField("_isPlayingAnnouncement", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(system)!;
                Assert.That(playing, Is.EqualTo(scenario == "enabled"));
            });
        }
        finally
        {
            await server.WaitPost(() =>
            {
                handler.Complete([]);
                field.SetValue(manager, originalClient);
                config.SetCVar(SunriseCCVars.TTSApiUrl, originalUrl);
                config.SetCVar(SunriseCCVars.TTSEnabled, originalEnabled);
            });
        }
        await pair.CleanReturnAsync();
    }

    [TestCase(1.2f)]
    [TestCase(0.6f)]
    public async Task GlobalTtsBypassesSpeakersAndRespectsBothSwitches(float volume)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var config = server.ResolveDependency<IConfigurationManager>();
        var manager = server.ResolveDependency<TTSManager>();
        var clientField = typeof(TTSManager).GetField("_httpClient", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var originalClient = (HttpClient) clientField.GetValue(manager)!;
        var wasEnabled = config.GetCVar(SunriseCCVars.TTSEnabled);
        var originalUrl = config.GetCVar(SunriseCCVars.TTSApiUrl);
        using var handler = new SynthesisHandler();
        using var client = new HttpClient(handler);
        var counts = new int[4];
        try
        {
            await server.WaitPost(() =>
            {
                // Подменяем только HTTP-транспорт провайдера; объявление проходит через настоящие ChatSystem и TTSSystem.
                clientField.SetValue(manager, client);
                config.SetCVar(SunriseCCVars.TTSApiUrl, "https://tts.invalid/");
                config.SetCVar(SunriseCCVars.TTSEnabled, true);
                var chat = server.System<ChatSystem>();
                chat.DispatchGlobalAnnouncement("global", playDefault: false, globalTts: true, announceVoice: "Sentrybot", ttsVolumeModifier: volume);
                counts[0] = handler.Requests;
                chat.DispatchGlobalAnnouncement("muted", playDefault: false, playTts: false, globalTts: true, announceVoice: "Sentrybot");
                counts[1] = handler.Requests;
                chat.DispatchGlobalAnnouncement("speakers", announceVoice: "Sentrybot");
                counts[2] = handler.Requests;
                config.SetCVar(SunriseCCVars.TTSEnabled, false);
                chat.DispatchGlobalAnnouncement("disabled", playDefault: false, globalTts: true, announceVoice: "Sentrybot");
                counts[3] = handler.Requests;
            });
            await server.WaitAssertion(() => Assert.That(counts, Is.EqualTo(new[] { 1, 1, 1, 1 })));
        }
        finally
        {
            await server.WaitPost(() =>
            {
                clientField.SetValue(manager, originalClient);
                config.SetCVar(SunriseCCVars.TTSApiUrl, originalUrl);
                config.SetCVar(SunriseCCVars.TTSEnabled, wasEnabled);
            });
        }
        await pair.CleanReturnAsync();
    }

    [TestCase("enabled", 1.2f)]
    [TestCase("enabled", 0.6f)]
    [TestCase("disabledBefore", 1.2f)]
    [TestCase("disabledDuring", 1.2f)]
    [TestCase("roundChanged", 1.2f)]
    public async Task GlobalTtsDeliveryRechecksRecipientAndRound(string scenario, float volume)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings
        {
            Connected = true,
            DummyTicker = false,
            InLobby = true,
            Dirty = true,
        });
        var server = pair.Server;
        var config = server.ResolveDependency<IConfigurationManager>();
        var manager = server.ResolveDependency<TTSManager>();
        var field = typeof(TTSManager).GetField("_httpClient", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var originalClient = (HttpClient) field.GetValue(manager)!;
        var originalUrl = config.GetCVar(SunriseCCVars.TTSApiUrl);
        var originalEnabled = config.GetCVar(SunriseCCVars.TTSEnabled);
        using var handler = new DeferredSynthesisHandler();
        using var transport = new HttpClient(handler);
        var received = new List<PlayTTSEvent>();
        var network = pair.Client.ResolveDependency<IEntityNetworkManager>();
        void OnMessage(object sender, object message)
        {
            if (message is PlayTTSEvent ev)
                received.Add(ev);
        }

        try
        {
            await pair.Client.WaitPost(() =>
            {
                network.ReceivedSystemMessage += OnMessage;
                network.SendSystemNetworkMessage(new ClientOptionTTSEvent(scenario != "disabledBefore"));
            });
            await pair.RunTicksSync(5);
            await server.WaitPost(() =>
            {
                field.SetValue(manager, transport);
                config.SetCVar(SunriseCCVars.TTSApiUrl, "https://tts.invalid/");
                config.SetCVar(SunriseCCVars.TTSEnabled, true);
                server.System<ChatSystem>().DispatchGlobalAnnouncement("successful synthesis",
                    playDefault: false, globalTts: true, announceVoice: "Sentrybot", ttsVolumeModifier: volume);
            });
            await server.WaitAssertion(() =>
                Assert.That(handler.Requests, Is.EqualTo(scenario == "disabledBefore" ? 0 : 1)));

            if (scenario == "disabledDuring")
            {
                await pair.Client.WaitPost(() => network.SendSystemNetworkMessage(new ClientOptionTTSEvent(false)));
                await pair.RunTicksSync(5);
            }
            if (scenario == "roundChanged")
            {
                await server.WaitPost(() => server.System<GameTicker>().RestartRound());
                await pair.RunUntilSynced();
            }

            await server.WaitPost(() =>
            {
                // Успешный ответ завершаем в серверном потоке; продолжение async void не остаётся в фоне.
                using var stream = server.ResolveDependency<IResourceManager>().ContentFileRead("/Audio/Effects/beep1.ogg");
                using var bytes = new MemoryStream();
                stream.CopyTo(bytes);
                handler.Complete(bytes.ToArray());
            });
            await pair.RunTicksSync(10);
            await pair.Client.WaitAssertion(() =>
            {
                Assert.That(received, Has.Count.EqualTo(scenario == "enabled" ? 1 : 0));
                if (received.Count == 0)
                    return;
                Assert.Multiple(() =>
                {
                    Assert.That(received[0].SourceUid, Is.Null);
                    Assert.That(received[0].IsRadio, Is.False);
                    Assert.That(received[0].VolumeModifier, Is.EqualTo(volume));
                    Assert.That(received[0].Data, Is.Not.Empty);
                });
            });
        }
        finally
        {
            await server.WaitPost(() =>
            {
                handler.Complete([]);
                field.SetValue(manager, originalClient);
                config.SetCVar(SunriseCCVars.TTSApiUrl, originalUrl);
                config.SetCVar(SunriseCCVars.TTSEnabled, originalEnabled);
            });
            await pair.Client.WaitPost(() =>
            {
                network.ReceivedSystemMessage -= OnMessage;
                network.SendSystemNetworkMessage(new ClientOptionTTSEvent(true));
            });
            await pair.RunTicksSync(2);
        }
        await pair.CleanReturnAsync();
    }

    private sealed class DeferredSynthesisHandler : HttpMessageHandler
    {
        private readonly TaskCompletionSource<HttpResponseMessage> _response = new();
        public int Requests;

        public void Complete(byte[] data)
        {
            if (!_response.Task.IsCompleted)
                _response.SetResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(data) });
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref Requests);
            return _response.Task;
        }
    }

    private sealed class SynthesisHandler : HttpMessageHandler
    {
        public int Requests;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref Requests);
            // Синтезатор сообщает об ограничении: проверяем маршрутизацию без декодирования звука и внешних запросов.
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.TooManyRequests));
        }
    }
}
