using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics;
using Content.Client._Sunrise.AnnouncementSpeaker;
using Content.Client._Sunrise.Audio;
using Content.Client.Gameplay;
using Content.Server._Sunrise.ClockworkCult.GameRule;
using Content.Server._Sunrise.ClockworkCult.Heart;
using Content.Server.GameTicking;
using Content.Shared._Sunrise.AnnouncementSpeaker.Events;
using Content.Shared._Sunrise.Audio;
using Content.Shared._Sunrise.ClockworkCult;
using Content.Shared._Sunrise.SunriseCCVars;
using Content.Shared._Sunrise.TTS;
using Content.Shared.GameTicking;
using Robust.Client.Audio;
using Robust.Client.Graphics;
using Robust.Client.State;
using Robust.Shared;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Configuration;
using Robust.Shared.ContentPack;
using Robust.Shared.GameObjects;
using Robust.Shared.Graphics;
using Robust.Shared.Map;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using AudioComponent = Robust.Shared.Audio.Components.AudioComponent;

namespace Content.IntegrationTests.Tests._Sunrise.ClockworkCult;

[TestFixture]
public sealed class ClockworkApocalypseAudioTest
{
    private static readonly EntProtoId ClockworkRule = "ClockworkCult";

    [Test]
    public async Task LateObserverReceivesCurrentSilenceAndCancellation()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, DummyTicker = false, Dirty = true });
        var server = pair.Server;
        var client = pair.Client;
        var map = await pair.CreateTestMap();
        var em = server.EntMan;
        var ticker = server.System<GameTicker>();
        var audio = client.System<AudioModifierSystem>();
        EntityUid ratvar = default;
        await client.WaitPost(() => client.ResolveDependency<IStateManager>().RequestStateChange<GameplayState>());
        await pair.RunTicksSync(10);
        var heart = server.System<HeartOfRatvarSystem>();
        await server.WaitAssertion(() =>
        {
            var id = ticker.AddGameRule(ClockworkRule);
            ticker.StartGameRule(id);
            var rule = em.GetComponent<ClockworkCultRuleComponent>(id);
            rule.Stage = ClockworkCultStage.HasRisen;
            rule.ApocalypseActive = true;
            rule.ApocalypseStage = ClockworkApocalypseStage.Delta;
            rule.ApocalypseStartTime = server.Timing.CurTime - TimeSpan.FromSeconds(rule.ApocalypseClimaxDelay - 0.75f);
            rule.ApocalypseMapId = map.MapId;
            ratvar = em.SpawnEntity("SunriseRatvarJusticiar", map.GridCoords);
            rule.ActiveRatvar = ratvar;
            Assert.That(heart.BuildCurrentShaderPhaseEvent().Audio, Is.Not.Null);
            var session = server.PlayerMan.GetSessionById(pair.Player!.UserId);
            Assert.That(server.PlayerMan.SetAttachedEntity(session, em.SpawnEntity("MobObserver", map.GridCoords)), Is.True);
        });
        await pair.RunSeconds(0.5f);
        await server.WaitAssertion(() => Assert.That(heart.BuildCurrentShaderPhaseEvent().Phase, Is.EqualTo(ClockworkWorldShaderPhase.Presence)));
        await client.WaitAssertion(() =>
        {
            Assert.That(client.ResolveDependency<IStateManager>().CurrentState, Is.TypeOf<GameplayState>());
            Assert.That(audio.HasModifier("clockwork-apocalypse"), Is.True);
            Assert.That(audio.CurrentSnapshot.World.Gain, Is.Zero);
        });
        await server.WaitPost(() => em.DeleteEntity(ratvar));
        await pair.RunSeconds(0.5f);
        await client.WaitAssertion(() => Assert.That(audio.CurrentSnapshot, Is.EqualTo(AudioModifierSnapshot.Identity)));
        await pair.CleanReturnAsync();
    }

    [TestCase(ClockworkWorldShaderPhase.None)]
    [TestCase(ClockworkWorldShaderPhase.Climax)]
    public async Task SilenceIncludesNewAnnouncementsAndPreservesUserMasterVolume(ClockworkWorldShaderPhase resetPhase)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        await pair.Server.WaitPost(() => pair.Server.CfgMan.SetCVar(SunriseCCVars.TTSEnabled, true));
        await pair.RunTicksSync(3);
        var client = pair.Client;
        var em = client.EntMan;
        IAudioManager manager = null!;
        IConfigurationManager config = null!;
        IEyeManager eyes = null!;
        IEye previousEye = null!;
        AudioModifierSystem modifiers = null!;
        EntityUid map = default;
        EntityUid nonGameplayStream = default;
        EntityUid serverChargeStream = default;
        EntityUid clientChargeStream = default;
        var streams = new List<EntityUid>();
        ClockworkApocalypseAudioState state = default;
        var originalGain = 0f;
        var originalSetting = 0f;

        await client.WaitPost(() =>
        {
            // С DummyTicker клиент сам не переходит из меню в игру.
            client.ResolveDependency<IStateManager>().RequestStateChange<GameplayState>();
            manager = client.ResolveDependency<IAudioManager>();
            config = client.CfgMan;
            modifiers = client.System<AudioModifierSystem>();
            originalGain = manager.BaseGain;
            originalSetting = config.GetCVar(CVars.AudioMasterVolume);
            config.SetCVar(CVars.AudioMasterVolume, 0.8f);
            manager.SetMasterGain(0.8f);
            config.SetCVar(SunriseCCVars.TTSClientEnabled, true);
            config.SetCVar(SunriseCCVars.TTSAnnounceVolume, 0.5f);
            var now = client.Timing.CurTime;
            state = new ClockworkApocalypseAudioState(
                now - TimeSpan.FromSeconds(10),
                now - TimeSpan.FromSeconds(2),
                now - TimeSpan.FromSeconds(1),
                now + TimeSpan.FromSeconds(5),
                now + TimeSpan.FromSeconds(10));
            em.EventBus.RaiseEvent(EventSource.Network,
                new ClockworkApocalypseOverlayEvent(ClockworkWorldShaderPhase.Presence, duration: 90f, audio: state));
        });
        await client.WaitAssertion(() =>
        {
            Assert.That(modifiers.CurrentSnapshot.World.Gain, Is.Zero);
            Assert.That(modifiers.CurrentSnapshot.Global.Gain, Is.Zero);
            Assert.That(manager.BaseGain, Is.EqualTo(0.8f).Within(0.00001f));
        });

        await client.WaitPost(() =>
        {
            using var input = client.ResolveDependency<IResourceManager>().ContentFileRead("/Audio/_Sunrise/Announcements/announce_dig.ogg");
            using var bytes = new MemoryStream();
            input.CopyTo(bytes);
            var data = bytes.ToArray();
            em.EventBus.RaiseEvent(EventSource.Network, new PlayTTSEvent(data, isAnnouncement: true));

            map = client.System<SharedMapSystem>().CreateMap(out var mapId);
            eyes = client.ResolveDependency<IEyeManager>();
            previousEye = eyes.CurrentEye;
            eyes.CurrentEye = new Robust.Shared.Graphics.Eye { Position = new MapCoordinates(Vector2.Zero, mapId) };
            var source = new StationAnnouncementSource(em.GetNetEntity(map),
                em.GetNetCoordinates(new EntityCoordinates(map, Vector2.Zero)), 1f, 30f);
            em.EventBus.RaiseEvent(EventSource.Network, new PlayStationAnnouncementEvent(1, [source], data, null, AudioParams.Default));
            client.System<StationAnnouncementSystem>().FrameUpdate(0.01f);
            var query = em.EntityQueryEnumerator<AudioComponent>();
            while (query.MoveNext(out var uid, out var component))
            {
                if (component.FileName == string.Empty)
                    streams.Add(uid);
            }
            var effect = client.System<AudioSystem>().PlayGlobal(new SoundPathSpecifier("/Audio/Effects/double_beep.ogg"), Filter.Local(), false);
            if (effect != null)
                streams.Add(effect.Value.Entity);

            var nonGameplay = client.System<AudioSystem>().PlayGlobal(new SoundPathSpecifier("/Audio/Effects/double_beep.ogg"), Filter.Local(), false);
            if (nonGameplay != null)
            {
                nonGameplayStream = nonGameplay.Value.Entity;
                modifiers.MarkIgnored(nonGameplayStream);
            }

            modifiers.FrameUpdate(0f);
        });
        await client.WaitAssertion(() =>
        {
            Assert.That(streams, Has.Count.EqualTo(3));
            foreach (var stream in streams)
            {
                var comp = em.GetComponent<AudioComponent>(stream);
                Assert.That(comp.Params.Volume, Is.GreaterThan(float.NegativeInfinity));
                Assert.That(modifiers.GetEffectiveGain(stream, comp), Is.Zero,
                    "Новые игровые потоки не должны обходить общую паузу тишины.");
            }

            Assert.That(nonGameplayStream, Is.Not.EqualTo(default(EntityUid)));
            var nonGameplayComp = em.GetComponent<AudioComponent>(nonGameplayStream);
            Assert.That(modifiers.GetEffectiveGain(nonGameplayStream, nonGameplayComp), Is.GreaterThan(0f),
                "Неигровые потоки с IgnoreAudioModifiersComponent не должны глушиться.");
            Assert.That(manager.BaseGain, Is.EqualTo(0.8f).Within(0.00001f));
        });

        await pair.Server.WaitPost(() =>
        {
            var serverAudio = pair.Server.EntMan.System<SharedAudioSystem>();
            var charge = serverAudio.PlayGlobal(new SoundPathSpecifier("/Audio/Effects/double_beep.ogg"), Filter.Broadcast(), false);
            if (charge != null)
            {
                serverChargeStream = charge.Value.Entity;
                var ignore = pair.Server.EntMan.EnsureComponent<IgnoreAudioModifiersComponent>(serverChargeStream);
                pair.Server.EntMan.Dirty(serverChargeStream, ignore);
            }
        });
        await pair.RunTicksSync(5);
        await client.WaitAssertion(() =>
        {
            var netCharge = pair.Server.EntMan.GetNetEntity(serverChargeStream);
            clientChargeStream = em.GetEntity(netCharge);
            Assert.That(em.HasComponent<IgnoreAudioModifiersComponent>(clientChargeStream), Is.True);
            var chargeComp = em.GetComponent<AudioComponent>(clientChargeStream);
            Assert.That(modifiers.GetEffectiveGain(clientChargeStream, chargeComp), Is.EqualTo(1f).Within(0.00001f),
                "Сетевой поток подготовки волны с IgnoreAudioModifiersComponent не должен затухать.");
        });

        await client.WaitPost(() => config.SetCVar(CVars.AudioMasterVolume, 0.4f));
        await client.WaitAssertion(() =>
        {
            Assert.That(modifiers.CurrentSnapshot.World.Gain, Is.Zero);
            Assert.That(modifiers.CurrentSnapshot.Global.Gain, Is.Zero);
            Assert.That(config.GetCVar(CVars.AudioMasterVolume), Is.EqualTo(0.4f));
        });
        await client.WaitPost(() => em.EventBus.RaiseEvent(EventSource.Network, new ClockworkApocalypseOverlayEvent(resetPhase)));
        await client.WaitAssertion(() =>
        {
            Assert.That(modifiers.CurrentSnapshot, Is.EqualTo(AudioModifierSnapshot.Identity));
            foreach (var stream in streams)
            {
                var comp = em.GetComponent<AudioComponent>(stream);
                Assert.That(modifiers.GetEffectiveGain(stream, comp), Is.GreaterThan(0f));
            }
        });

        await client.WaitPost(() =>
        {
            em.EventBus.RaiseEvent(EventSource.Network,
                new ClockworkApocalypseOverlayEvent(ClockworkWorldShaderPhase.Presence, duration: 90f, audio: state));
            em.EventBus.RaiseEvent(EventSource.Network, new RoundRestartCleanupEvent());
        });
        await client.WaitAssertion(() => Assert.That(modifiers.CurrentSnapshot, Is.EqualTo(AudioModifierSnapshot.Identity)));

        await client.WaitPost(() =>
        {
            em.EventBus.RaiseEvent(EventSource.Network,
                new ClockworkApocalypseOverlayEvent(ClockworkWorldShaderPhase.Climax, audio: state));
        });
        await client.WaitAssertion(() => Assert.That(modifiers.CurrentSnapshot.World.Gain, Is.Zero));

        await client.WaitPost(() =>
        {
            em.EventBus.RaiseEvent(EventSource.Network,
                new ClockworkApocalypseOverlayEvent(ClockworkWorldShaderPhase.Presence, audio: state));
            manager.SetMasterGain(0.6f);
            modifiers.FrameUpdate(0f);
        });
        await client.WaitAssertion(() =>
        {
            Assert.That(modifiers.CurrentSnapshot.World.Gain, Is.Zero);
            Assert.That(manager.BaseGain, Is.EqualTo(0.6f).Within(0.00001f));
        });

        await client.WaitPost(() =>
        {
            var expired = state with { End = client.Timing.CurTime - TimeSpan.FromSeconds(1) };
            em.EventBus.RaiseEvent(EventSource.Network,
                new ClockworkApocalypseOverlayEvent(ClockworkWorldShaderPhase.Presence, audio: expired));
        });
        await client.WaitAssertion(() =>
        {
            Assert.That(modifiers.CurrentSnapshot, Is.EqualTo(AudioModifierSnapshot.Identity));
            Assert.That(manager.BaseGain, Is.EqualTo(0.6f).Within(0.00001f));
        });

        await pair.Server.WaitPost(() =>
        {
            if (pair.Server.EntMan.EntityExists(serverChargeStream))
                pair.Server.EntMan.DeleteEntity(serverChargeStream);
        });
        await client.WaitPost(() =>
        {
            eyes.CurrentEye = previousEye;
            foreach (var stream in streams)
            {
                if (em.EntityExists(stream))
                    em.DeleteEntity(stream);
            }
            if (em.EntityExists(nonGameplayStream))
                em.DeleteEntity(nonGameplayStream);
            if (em.EntityExists(map))
                em.DeleteEntity(map);
            config.SetCVar(CVars.AudioMasterVolume, originalSetting);
            manager.SetMasterGain(originalGain);
        });
        await pair.RunTicksSync(2);
        await pair.CleanReturnAsync();
    }
}
