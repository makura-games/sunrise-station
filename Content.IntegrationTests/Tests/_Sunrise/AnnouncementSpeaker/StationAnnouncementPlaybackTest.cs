using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using Content.Client._Sunrise.AnnouncementSpeaker;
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
    public async Task PlaybackSurvivesSpeakerAndStreamChanges()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        await pair.Server.WaitPost(() => pair.Server.CfgMan.SetCVar(SunriseCCVars.TTSEnabled, true));
        await pair.RunTicksSync(3);
        var client = pair.Client;
        var em = client.EntMan;
        StationAnnouncementSystem player = null!;
        SharedTransformSystem transforms = null!;
        AudioSystem audio = null!;
        IEyeManager eyes = null!;
        IConfigurationManager config = null!;
        IEye previousEye = null!;
        EntityUid map = default, grid = default, first = default, second = default;
        MapId mapId = default;
        StationAnnouncementSource source = default;
        EntityUid firstStream = default;

        List<EntityUid> AudibleStreams()
        {
            var result = new List<EntityUid>();
            var query = em.EntityQueryEnumerator<AudioComponent>();
            while (query.MoveNext(out var uid, out var component))
            {
                if (!em.IsQueuedForDeletion(uid) && component.FileName == string.Empty && !float.IsNegativeInfinity(component.Params.Volume))
                    result.Add(uid);
            }
            return result;
        }

        void UpdateSources(params StationAnnouncementSource[] sources)
        {
            em.EventBus.RaiseEvent(EventSource.Network, new UpdateStationAnnouncementSpeakersEvent(1, sources.ToList()));
        }

        await client.WaitPost(() =>
        {
            player = client.System<StationAnnouncementSystem>();
            transforms = client.System<SharedTransformSystem>();
            audio = client.System<AudioSystem>();
            eyes = client.ResolveDependency<IEyeManager>();
            config = client.ResolveDependency<IConfigurationManager>();
            previousEye = eyes.CurrentEye;
            config.SetCVar(SunriseCCVars.TTSClientEnabled, true);
            map = client.System<SharedMapSystem>().CreateMap(out mapId);
            grid = em.SpawnEntity(null, new EntityCoordinates(map, Vector2.Zero));
            first = em.SpawnEntity(null, new EntityCoordinates(grid, new Vector2(2, 0)));
            second = em.SpawnEntity(null, new EntityCoordinates(grid, new Vector2(3, 0)));
            eyes.CurrentEye = new Robust.Shared.Graphics.Eye { Position = new MapCoordinates(Vector2.Zero, mapId) };
            source = new StationAnnouncementSource(em.GetNetEntity(first), em.GetNetCoordinates(new EntityCoordinates(grid, new Vector2(2, 0))), 1f, 30f);
            em.EventBus.RaiseEvent(EventSource.Network, new PlayStationAnnouncementEvent(1, [source], Silence(), null, AudioParams.Default));
            player.FrameUpdate(0.01f);
        });
        await client.WaitAssertion(() =>
        {
            Assert.That(AudibleStreams(), Has.Count.EqualTo(1));
            firstStream = AudibleStreams()[0];
        });

        await client.WaitPost(() =>
        {
            transforms.DetachEntity(first);
            source = source with { Range = 50f };
            UpdateSources(source);
            player.FrameUpdate(0.01f);
        });
        await client.WaitAssertion(() =>
        {
            Assert.That(transforms.GetMapCoordinates(firstStream).MapId, Is.EqualTo(mapId));
            Assert.That(em.GetComponent<AudioComponent>(firstStream).MaxDistance, Is.EqualTo(audio.GetAudioDistance(50f)).Within(0.01f));
        });

        await client.WaitPost(() =>
        {
            em.DeleteEntity(firstStream);
            UpdateSources(source);
            player.FrameUpdate(0.01f);
            player.FrameUpdate(0.01f);
        });
        await client.WaitAssertion(() => Assert.That(AudibleStreams(), Has.Count.EqualTo(1)));

        await client.WaitPost(() =>
        {
            firstStream = AudibleStreams()[0];
            IAudioSource outgoing = em.GetComponent<AudioComponent>(firstStream);
            // У headless-источника StartPlaying не меняет Playing: задаём состояние воспроизводящего устройства.
            outgoing.Playing = true;
            outgoing.PlaybackPosition = 3f;
            var other = new StationAnnouncementSource(em.GetNetEntity(second), em.GetNetCoordinates(new EntityCoordinates(grid, new Vector2(3, 0))), 5f, 30f);
            UpdateSources(source, other);
            player.FrameUpdate(0.05f);
        });
        await client.WaitAssertion(() =>
        {
            var streams = AudibleStreams();
            Assert.That(streams, Has.Count.EqualTo(2));
            var incoming = streams.Single(uid => uid != firstStream);
            Assert.That(em.GetComponent<AudioComponent>(incoming).Params.PlayOffsetSeconds, Is.EqualTo(3f).Within(0.01f));
        });

        await client.WaitPost(() =>
        {
            transforms.SetLocalPosition(grid, new Vector2(5, 0));
            player.FrameUpdate(0.2f);
        });
        await client.WaitAssertion(() =>
        {
            Assert.That(AudibleStreams(), Has.Count.EqualTo(1));
            Assert.That(transforms.GetMapCoordinates(AudibleStreams()[0]).Position.X, Is.EqualTo(8f).Within(0.01f));
        });
        await client.WaitPost(() =>
        {
            config.SetCVar(SunriseCCVars.TTSClientEnabled, false);
            eyes.CurrentEye = previousEye;
            em.DeleteEntity(map);
        });
        await pair.RunTicksSync(2);
        await client.WaitAssertion(() => Assert.That(AudibleStreams(), Is.Empty));
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task AnnouncementVolumeDoesNotChangeSignalOrDependOnVoiceVolume()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        await pair.Server.WaitPost(() => pair.Server.CfgMan.SetCVar(SunriseCCVars.TTSEnabled, true));
        await pair.RunTicksSync(3);
        var client = pair.Client;
        var em = client.EntMan;
        StationAnnouncementSystem player = null!;
        IConfigurationManager config = null!;
        IEyeManager eyes = null!;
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

        await client.WaitPost(() =>
        {
            player = client.System<StationAnnouncementSystem>();
            config = client.CfgMan;
            config.SetCVar(SunriseCCVars.TTSClientEnabled, true);
            config.SetCVar(SunriseCCVars.TTSVolume, 0f);
            config.SetCVar(SunriseCCVars.TTSAnnounceVolume, 0.25f);
            map = client.System<SharedMapSystem>().CreateMap(out var mapId);
            eyes = client.ResolveDependency<IEyeManager>();
            previousEye = eyes.CurrentEye;
            eyes.CurrentEye = new Robust.Shared.Graphics.Eye { Position = new MapCoordinates(Vector2.Zero, mapId) };
            var source = new StationAnnouncementSource(em.GetNetEntity(map), em.GetNetCoordinates(new EntityCoordinates(map, Vector2.Zero)), 1f, 30f);
            var signal = new ResolvedPathSpecifier("/Audio/_Sunrise/Announcements/announce_dig.ogg");
            em.EventBus.RaiseEvent(EventSource.Network, new PlayStationAnnouncementEvent(2, [source], Silence(), signal,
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
            config.SetCVar(SunriseCCVars.TTSAnnounceVolume, 0f);
            player.FrameUpdate(0.01f);
        });
        await client.WaitAssertion(() =>
            Assert.That(em.GetComponent<AudioComponent>(Streams()[0]).Params.Volume, Is.EqualTo(-3f).Within(0.001f)));
        await client.WaitPost(() => config.SetCVar(SunriseCCVars.TTSAnnounceVolume, 0.25f));

        var deadline = DateTime.UtcNow.AddSeconds(3);
        while (speech == null && DateTime.UtcNow < deadline)
        {
            await Task.Delay(20);
            await client.WaitPost(() =>
            {
                player.FrameUpdate(0.02f);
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
            config.SetCVar(SunriseCCVars.TTSVolume, 1f);
            config.SetCVar(SunriseCCVars.TTSAnnounceVolume, 0.75f);
            player.FrameUpdate(0.01f);
        });
        await client.WaitAssertion(() =>
            Assert.That(em.GetComponent<AudioComponent>(speech!.Value).Params.Volume,
                Is.EqualTo(Robust.Shared.Audio.Systems.SharedAudioSystem.GainToVolume(0.75f)).Within(0.001f)));
        await client.WaitPost(() =>
        {
            config.SetCVar(SunriseCCVars.TTSClientEnabled, false);
            eyes.CurrentEye = previousEye;
            em.DeleteEntity(map);
        });
        await pair.RunTicksSync(2);
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task GlobalAnnouncementAndOrdinarySpeechHaveIndependentVolume()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var client = pair.Client;
        var em = client.EntMan;
        var streams = new List<EntityUid>();
        await client.WaitPost(() =>
        {
            client.CfgMan.SetCVar(SunriseCCVars.TTSVolume, 0.25f);
            client.CfgMan.SetCVar(SunriseCCVars.TTSAnnounceVolume, 0.75f);
            using var input = client.ResolveDependency<IResourceManager>().ContentFileRead("/Audio/_Sunrise/Announcements/announce_dig.ogg");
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
                Assert.That(volumes[0], Is.EqualTo(Robust.Shared.Audio.Systems.SharedAudioSystem.GainToVolume(0.25f)).Within(0.001f));
                Assert.That(volumes[1], Is.EqualTo(Robust.Shared.Audio.Systems.SharedAudioSystem.GainToVolume(0.75f)).Within(0.001f));
            });
        });
        await client.WaitPost(() =>
        {
            foreach (var stream in streams)
                em.DeleteEntity(stream);
        });
        await pair.CleanReturnAsync();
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
}
