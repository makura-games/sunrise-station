using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using Content.Client._Sunrise.AnnouncementSpeaker;
using Content.IntegrationTests.Pair;
using Content.Shared._Sunrise.AnnouncementSpeaker.Events;
using Content.Shared._Sunrise.SunriseCCVars;
using Content.Shared._Sunrise.TTS;
using Robust.Client.Audio;
using Robust.Client.Graphics;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Components;
using Robust.Shared.Audio.Sources;
using Robust.Shared.Configuration;
using Robust.Shared.ContentPack;
using Robust.Shared.GameObjects;
using Robust.Shared.Graphics;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._Sunrise.AnnouncementSpeaker;

[TestFixture]
public sealed class StationAnnouncementPlaybackTest
{
    [Test]
    public async Task AnnouncementStreamSurvivesSpeakerEntityDeletionAndUpdatesRange()
    {
        await using var ctx = await CreateAnnouncementContext();
        EntityUid stream = default;

        await ctx.Pair.Client.WaitAssertion(() =>
        {
            var streams = ctx.AudibleStreams();
            Assert.That(streams, Has.Count.EqualTo(1));
            stream = streams[0];
        });

        await ctx.Pair.Client.WaitPost(() =>
        {
            ctx.Transforms.DetachEntity(ctx.First);
            ctx.Source = ctx.Source with { Range = 50f };
            ctx.UpdateSources(ctx.Source);
            ctx.Player.FrameUpdate(0.01f);
        });

        await ctx.Pair.Client.WaitAssertion(() =>
        {
            Assert.That(ctx.Transforms.GetMapCoordinates(stream).MapId, Is.EqualTo(ctx.MapId));
            Assert.That(ctx.EntMan.GetComponent<AudioComponent>(stream).MaxDistance,
                Is.EqualTo(ctx.Audio.GetAudioDistance(50f)).Within(0.01f));
        });
    }

    [Test]
    public async Task AnnouncementRecreatesDeletedStreamForActiveSpeaker()
    {
        await using var ctx = await CreateAnnouncementContext();
        EntityUid firstStream = default;

        await ctx.Pair.Client.WaitPost(() =>
        {
            firstStream = ctx.AudibleStreams()[0];
            ctx.EntMan.DeleteEntity(firstStream);
            ctx.UpdateSources(ctx.Source);
            ctx.Player.FrameUpdate(0.01f);
            ctx.Player.FrameUpdate(0.01f);
        });

        await ctx.Pair.Client.WaitAssertion(() =>
        {
            var streams = ctx.AudibleStreams();
            Assert.That(streams, Has.Count.EqualTo(1));
            Assert.That(streams[0], Is.Not.EqualTo(firstStream));
        });
    }

    [Test]
    public async Task AnnouncementCrossfadesToSecondSpeakerPreservingPlaybackOffset()
    {
        await using var ctx = await CreateAnnouncementContext();
        EntityUid firstStream = default;

        await ctx.Pair.Client.WaitPost(() =>
        {
            firstStream = ctx.AudibleStreams()[0];
            IAudioSource outgoing = ctx.EntMan.GetComponent<AudioComponent>(firstStream);
            // У headless-источника StartPlaying не меняет Playing: задаём состояние воспроизводящего устройства.
            outgoing.Playing = true;
            outgoing.PlaybackPosition = 3f;
            var other = new StationAnnouncementSource(
                ctx.EntMan.GetNetEntity(ctx.Second),
                ctx.EntMan.GetNetCoordinates(new EntityCoordinates(ctx.Grid, new Vector2(3, 0))),
                5f,
                30f);
            ctx.UpdateSources(ctx.Source, other);
            ctx.Player.FrameUpdate(0.05f);
        });

        await ctx.Pair.Client.WaitAssertion(() =>
        {
            var streams = ctx.AudibleStreams();
            Assert.That(streams, Has.Count.EqualTo(2));
            var incoming = streams.Single(uid => uid != firstStream);
            Assert.That(ctx.EntMan.GetComponent<AudioComponent>(incoming).Params.PlayOffsetSeconds,
                Is.EqualTo(3f).Within(0.01f));
        });

        await ctx.Pair.Client.WaitPost(() =>
        {
            ctx.Transforms.SetLocalPosition(ctx.Grid, new Vector2(5, 0));
            ctx.Player.FrameUpdate(0.2f);
        });

        await ctx.Pair.Client.WaitAssertion(() =>
        {
            var streams = ctx.AudibleStreams();
            Assert.That(streams, Has.Count.EqualTo(1));
            Assert.That(ctx.Transforms.GetMapCoordinates(streams[0]).Position.X, Is.EqualTo(8f).Within(0.01f));
        });
    }

    [Test]
    public async Task AnnouncementVolumeDoesNotChangeSignalOrDependOnVoiceVolume()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var serverCfg = pair.Server.CfgMan;
        var clientCfg = pair.Client.CfgMan;
        var oldServerTts = serverCfg.GetCVar(SunriseCCVars.TTSEnabled);
        var oldClientTts = clientCfg.GetCVar(SunriseCCVars.TTSClientEnabled);
        var oldVoiceVolume = clientCfg.GetCVar(SunriseCCVars.TTSVolume);
        var oldAnnounceVolume = clientCfg.GetCVar(SunriseCCVars.TTSAnnounceVolume);

        await pair.Server.WaitPost(() => serverCfg.SetCVar(SunriseCCVars.TTSEnabled, true));
        await pair.RunTicksSync(3);

        var client = pair.Client;
        var em = client.EntMan;
        var player = client.System<StationAnnouncementSystem>();
        var eyes = client.ResolveDependency<IEyeManager>();
        IEye previousEye = null!;
        EntityUid map = default;
        EntityUid? speech = null;

        List<EntityUid> Streams()
        {
            var result = new List<EntityUid>();
            var query = em.EntityQueryEnumerator<AudioComponent>();
            while (query.MoveNext(out var uid, out var component))
            {
                if (!em.IsQueuedForDeletion(uid) && component.FileName == string.Empty)
                    result.Add(uid);
            }

            return result;
        }

        try
        {
            await client.WaitPost(() =>
            {
                clientCfg.SetCVar(SunriseCCVars.TTSClientEnabled, true);
                clientCfg.SetCVar(SunriseCCVars.TTSVolume, 0f);
                clientCfg.SetCVar(SunriseCCVars.TTSAnnounceVolume, 0.25f);
                map = client.System<SharedMapSystem>().CreateMap(out var mapId);
                previousEye = eyes.CurrentEye;
                eyes.CurrentEye = new Robust.Shared.Graphics.Eye { Position = new MapCoordinates(Vector2.Zero, mapId) };
                var source = new StationAnnouncementSource(
                    em.GetNetEntity(map),
                    em.GetNetCoordinates(new EntityCoordinates(map, Vector2.Zero)),
                    1f,
                    30f);
                var signal = new ResolvedPathSpecifier("/Audio/_Sunrise/Announcements/announce_dig.ogg");
                em.EventBus.RaiseEvent(EventSource.Network, new PlayStationAnnouncementEvent(
                    2,
                    [source],
                    Silence(),
                    signal,
                    AudioParams.Default.WithVolume(-3f).WithPitchScale(2f)));
                player.FrameUpdate(0.01f);
            });

            await client.WaitAssertion(() =>
            {
                Assert.That(Streams(), Has.Count.EqualTo(1));
                Assert.That(em.GetComponent<AudioComponent>(Streams()[0]).Params.Volume, Is.EqualTo(-3f).Within(0.001f));
            });

            await client.WaitPost(() =>
            {
                clientCfg.SetCVar(SunriseCCVars.TTSAnnounceVolume, 0f);
                player.FrameUpdate(0.01f);
            });
            await client.WaitAssertion(() =>
                Assert.That(em.GetComponent<AudioComponent>(Streams()[0]).Params.Volume, Is.EqualTo(-3f).Within(0.001f)));

            await client.WaitPost(() => clientCfg.SetCVar(SunriseCCVars.TTSAnnounceVolume, 0.25f));

            var deadline = DateTime.UtcNow.AddSeconds(6);
            while (speech == null && DateTime.UtcNow < deadline)
            {
                await Task.Delay(25);
                await client.WaitPost(() =>
                {
                    player.FrameUpdate(0.025f);
                    foreach (var uid in Streams())
                    {
                        if (em.GetComponent<AudioComponent>(uid).Params.Pitch == 1f)
                            speech = uid;
                    }
                });
            }

            await client.WaitAssertion(() =>
            {
                Assert.That(speech, Is.Not.Null);
                Assert.That(em.GetComponent<AudioComponent>(speech!.Value).Params.Volume,
                    Is.EqualTo(Robust.Shared.Audio.Systems.SharedAudioSystem.GainToVolume(0.25f)).Within(0.001f));
            });

            await client.WaitPost(() =>
            {
                clientCfg.SetCVar(SunriseCCVars.TTSVolume, 1f);
                clientCfg.SetCVar(SunriseCCVars.TTSAnnounceVolume, 0.75f);
                player.FrameUpdate(0.01f);
            });
            await client.WaitAssertion(() =>
                Assert.That(em.GetComponent<AudioComponent>(speech!.Value).Params.Volume,
                    Is.EqualTo(Robust.Shared.Audio.Systems.SharedAudioSystem.GainToVolume(0.75f)).Within(0.001f)));
        }
        finally
        {
            await client.WaitPost(() =>
            {
                clientCfg.SetCVar(SunriseCCVars.TTSAnnounceVolume, oldAnnounceVolume);
                clientCfg.SetCVar(SunriseCCVars.TTSVolume, oldVoiceVolume);
                clientCfg.SetCVar(SunriseCCVars.TTSClientEnabled, oldClientTts);
                eyes.CurrentEye = previousEye;
                if (map != default && em.EntityExists(map))
                    em.DeleteEntity(map);
            });
            await pair.Server.WaitPost(() => serverCfg.SetCVar(SunriseCCVars.TTSEnabled, oldServerTts));
            await pair.RunTicksSync(2);
        }

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task GlobalAnnouncementAndOrdinarySpeechHaveIndependentVolume()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var client = pair.Client;
        var em = client.EntMan;
        var oldVoiceVolume = client.CfgMan.GetCVar(SunriseCCVars.TTSVolume);
        var oldAnnounceVolume = client.CfgMan.GetCVar(SunriseCCVars.TTSAnnounceVolume);
        var streams = new List<EntityUid>();

        try
        {
            await client.WaitPost(() =>
            {
                client.CfgMan.SetCVar(SunriseCCVars.TTSVolume, 0.25f);
                client.CfgMan.SetCVar(SunriseCCVars.TTSAnnounceVolume, 0.75f);
                using var input = client.ResolveDependency<IResourceManager>()
                    .ContentFileRead("/Audio/_Sunrise/Announcements/announce_dig.ogg");
                using var bytes = new MemoryStream();
                input.CopyTo(bytes);
                var data = bytes.ToArray();
                em.EventBus.RaiseEvent(EventSource.Network, new PlayTTSEvent(data));
                em.EventBus.RaiseEvent(EventSource.Network, new PlayTTSEvent(data, isAnnouncement: true));
                var query = em.EntityQueryEnumerator<AudioComponent>();
                while (query.MoveNext(out var uid, out var component))
                {
                    if (component.Global && component.FileName == string.Empty)
                        streams.Add(uid);
                }
            });

            await client.WaitAssertion(() =>
            {
                Assert.That(streams, Has.Count.EqualTo(2));
                var volumes = streams.Select(uid => em.GetComponent<AudioComponent>(uid).Params.Volume).Order().ToArray();
                Assert.Multiple(() =>
                {
                    Assert.That(volumes[0],
                        Is.EqualTo(Robust.Shared.Audio.Systems.SharedAudioSystem.GainToVolume(0.25f)).Within(0.001f));
                    Assert.That(volumes[1],
                        Is.EqualTo(Robust.Shared.Audio.Systems.SharedAudioSystem.GainToVolume(0.75f)).Within(0.001f));
                });
            });
        }
        finally
        {
            await client.WaitPost(() =>
            {
                client.CfgMan.SetCVar(SunriseCCVars.TTSVolume, oldVoiceVolume);
                client.CfgMan.SetCVar(SunriseCCVars.TTSAnnounceVolume, oldAnnounceVolume);
                foreach (var stream in streams)
                {
                    if (em.EntityExists(stream))
                        em.DeleteEntity(stream);
                }
            });
        }

        await pair.CleanReturnAsync();
    }

    private async Task<AnnouncementContext> CreateAnnouncementContext()
    {
        var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var oldServerTts = pair.Server.CfgMan.GetCVar(SunriseCCVars.TTSEnabled);
        await pair.Server.WaitPost(() => pair.Server.CfgMan.SetCVar(SunriseCCVars.TTSEnabled, true));
        await pair.RunTicksSync(3);

        var ctx = new AnnouncementContext(pair, oldServerTts);
        await ctx.Initialize();
        return ctx;
    }

    private static byte[] Silence()
    {
        using var output = new MemoryStream();
        using var wave = new BinaryWriter(output);
        wave.Write(new byte[] { 82, 73, 70, 70 });
        wave.Write(60036);
        wave.Write(new byte[] { 87, 65, 86, 69, 102, 109, 116, 32 });
        wave.Write(16);
        wave.Write((ushort) 1);
        wave.Write((ushort) 1);
        wave.Write(1000);
        wave.Write(2000);
        wave.Write((ushort) 2);
        wave.Write((ushort) 16);
        wave.Write(new byte[] { 100, 97, 116, 97 });
        wave.Write(60000);
        wave.Write(new byte[60000]);
        return output.ToArray();
    }

    private sealed class AnnouncementContext : IAsyncDisposable
    {
        public readonly TestPair Pair;
        public readonly IEntityManager EntMan;
        public readonly StationAnnouncementSystem Player;
        public readonly SharedTransformSystem Transforms;
        public readonly AudioSystem Audio;
        private readonly IEyeManager _eyes;
        private readonly IConfigurationManager _config;
        private readonly bool _oldServerTts;
        private readonly bool _oldClientTts;
        private IEye _previousEye = null!;

        public EntityUid Map;
        public EntityUid Grid;
        public EntityUid First;
        public EntityUid Second;
        public MapId MapId;
        public StationAnnouncementSource Source;

        public AnnouncementContext(TestPair pair, bool oldServerTts)
        {
            Pair = pair;
            EntMan = Pair.Client.EntMan;
            Player = Pair.Client.System<StationAnnouncementSystem>();
            Transforms = Pair.Client.System<SharedTransformSystem>();
            Audio = Pair.Client.System<AudioSystem>();
            _eyes = Pair.Client.ResolveDependency<IEyeManager>();
            _config = Pair.Client.CfgMan;
            _oldServerTts = oldServerTts;
            _oldClientTts = _config.GetCVar(SunriseCCVars.TTSClientEnabled);
        }

        public async Task Initialize()
        {
            await Pair.Client.WaitPost(() =>
            {
                _previousEye = _eyes.CurrentEye;
                _config.SetCVar(SunriseCCVars.TTSClientEnabled, true);
                Map = Pair.Client.System<SharedMapSystem>().CreateMap(out MapId);
                Grid = EntMan.SpawnEntity(null, new EntityCoordinates(Map, Vector2.Zero));
                First = EntMan.SpawnEntity(null, new EntityCoordinates(Grid, new Vector2(2, 0)));
                Second = EntMan.SpawnEntity(null, new EntityCoordinates(Grid, new Vector2(3, 0)));
                _eyes.CurrentEye = new Robust.Shared.Graphics.Eye { Position = new MapCoordinates(Vector2.Zero, MapId) };
                Source = new StationAnnouncementSource(
                    EntMan.GetNetEntity(First),
                    EntMan.GetNetCoordinates(new EntityCoordinates(Grid, new Vector2(2, 0))),
                    1f,
                    30f);
                EntMan.EventBus.RaiseEvent(EventSource.Network,
                    new PlayStationAnnouncementEvent(1, [Source], Silence(), null, AudioParams.Default));
                Player.FrameUpdate(0.01f);
            });
        }

        public List<EntityUid> AudibleStreams()
        {
            var result = new List<EntityUid>();
            var query = EntMan.EntityQueryEnumerator<AudioComponent>();
            while (query.MoveNext(out var uid, out var component))
            {
                if (!EntMan.IsQueuedForDeletion(uid) &&
                    component.FileName == string.Empty &&
                    !float.IsNegativeInfinity(component.Params.Volume))
                    result.Add(uid);
            }

            return result;
        }

        public void UpdateSources(params StationAnnouncementSource[] sources)
        {
            EntMan.EventBus.RaiseEvent(EventSource.Network,
                new UpdateStationAnnouncementSpeakersEvent(1, sources.ToList()));
        }

        public async ValueTask DisposeAsync()
        {
            try
            {
                await Pair.Client.WaitPost(() =>
                {
                    _config.SetCVar(SunriseCCVars.TTSClientEnabled, _oldClientTts);
                    _eyes.CurrentEye = _previousEye;
                    if (Map != default && EntMan.EntityExists(Map))
                        EntMan.DeleteEntity(Map);
                });
                await Pair.Server.WaitPost(() => Pair.Server.CfgMan.SetCVar(SunriseCCVars.TTSEnabled, _oldServerTts));
                await Pair.RunTicksSync(2);
            }
            finally
            {
                await Pair.CleanReturnAsync();
            }
        }
    }
}
