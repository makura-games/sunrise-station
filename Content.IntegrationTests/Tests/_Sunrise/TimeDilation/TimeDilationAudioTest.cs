using System;
using System.Numerics;
using Content.Client._Sunrise.TimeDilation;
using Content.Shared._Sunrise.TimeDilation;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Components;
using Robust.Shared.Audio.Sources;
using Robust.Shared.Audio.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Spawners;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests._Sunrise.TimeDilation;

[TestFixture]
public sealed class TimeDilationAudioTest
{
    [Test]
    public async Task PositionalAudioUsesItsOwnFieldMultiplier()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var audio = server.System<SharedAudioSystem>();
        var transforms = server.System<SharedTransformSystem>();
        var timing = server.ResolveDependency<IGameTiming>();
        var map = await pair.CreateTestMap();
        var sound = new SoundPathSpecifier("/Audio/Effects/double_beep.ogg");
        EntityUid source = default, attached = default, stationary = default, mapAudio = default;
        EntityUid first = default, second = default;
        float remaining = 0f, stationaryRemaining = 0f;
        TimeSpan delay = default, frozenDelay = default, resumedAt = default;

        await server.WaitPost(() =>
        {
            var center = map.GridCoords;
            source = entities.SpawnEntity(null, center);
            first = SpawnField(0.5f);
            attached = audio.PlayPvs(sound, source)!.Value.Entity;
            stationary = audio.PlayPvs(sound, center)!.Value.Entity;
            mapAudio = audio.PlayPvs(sound, center)!.Value.Entity;
            audio.SetMapAudio((mapAudio, entities.GetComponent<AudioComponent>(mapAudio)));

            entities.GetComponent<TimedDespawnComponent>(attached).Lifetime = 1f;
            entities.GetComponent<TimedDespawnComponent>(stationary).Lifetime = 1f;
            entities.GetComponent<TimedDespawnComponent>(mapAudio).Lifetime = 1f;
        });

        await pair.RunSeconds(0.2f);
        await server.WaitAssertion(() =>
        {
            Assert.That(entities.GetComponent<TimeDilatedAudioComponent>(attached).Speed, Is.EqualTo(0.5f));
            Assert.That(entities.HasComponent<TimeDilatedAudioComponent>(mapAudio), Is.False);
            var elapsed = 1f - entities.GetComponent<TimedDespawnComponent>(mapAudio).Lifetime;
            Assert.That(elapsed, Is.GreaterThanOrEqualTo(0.18f));
            remaining = entities.GetComponent<TimedDespawnComponent>(attached).Lifetime;
            Assert.That(remaining, Is.EqualTo(1f - elapsed * 0.5f).Within(0.01f));
        });

        await server.WaitPost(() => second = SpawnField(0f));
        await pair.RunSeconds(0.2f);
        await server.WaitAssertion(() =>
        {
            var clock = entities.GetComponent<TimeDilatedAudioComponent>(attached);
            Assert.That(clock.Speed, Is.Zero);
            Assert.That(entities.GetComponent<TimedDespawnComponent>(attached).Lifetime, Is.EqualTo(remaining).Within(0.01f));
            frozenDelay = clock.GetDelay(timing.CurTime);
        });

        await server.WaitPost(() => transforms.SetCoordinates(source, map.GridCoords.Offset(5f * Vector2.UnitX)));
        await pair.RunSeconds(0.2f);
        await server.WaitAssertion(() =>
        {
            var clock = entities.GetComponent<TimeDilatedAudioComponent>(attached);
            Assert.That(clock.Speed, Is.EqualTo(1f));
            delay = clock.GetDelay(timing.CurTime);
            Assert.That(delay, Is.InRange(frozenDelay, frozenDelay + timing.TickPeriod * 2));
            Assert.That(entities.GetComponent<TimeDilatedAudioComponent>(stationary).Speed, Is.Zero);
            stationaryRemaining = entities.GetComponent<TimedDespawnComponent>(stationary).Lifetime;
            resumedAt = timing.CurTime;
        });

        await server.WaitPost(() =>
        {
            entities.DeleteEntity(first);
            entities.DeleteEntity(second);
        });
        await pair.RunSeconds(0.2f);
        await server.WaitAssertion(() =>
        {
            Assert.That(entities.GetComponent<TimeDilatedAudioComponent>(attached).GetDelay(timing.CurTime), Is.EqualTo(delay));
            Assert.That(entities.GetComponent<TimeDilatedAudioComponent>(stationary).Speed, Is.EqualTo(1f));
            var elapsed = (float) (timing.CurTime - resumedAt).TotalSeconds;
            Assert.That(entities.GetComponent<TimedDespawnComponent>(stationary).Lifetime,
                Is.EqualTo(stationaryRemaining - elapsed).Within(timing.TickPeriod.TotalSeconds + 0.002));
        });

        await pair.CleanReturnAsync();

        EntityUid SpawnField(float audioSpeed)
        {
            var uid = entities.SpawnEntity(null, map.GridCoords);
            var field = entities.AddComponent<TimeDilationFieldComponent>(uid);
            field.Radius = 2.5f;
            field.ProjectileSpeedMultiplier = 0.1f;
            field.AudioSpeedMultiplier = audioSpeed;
            return uid;
        }
    }

    [Test]
    public async Task ClientAppliesAndRestoresBaseAudioPitch()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var client = pair.Client;
        var entities = client.EntMan;
        var audio = client.System<SharedAudioSystem>();
        var playback = client.System<TimeDilatedAudioSystem>();
        EntityUid emitter = default;
        EntityUid uid = default;
        AudioComponent component = default!;
        TimeDilatedAudioComponent clock = default!;

        await client.WaitPost(() =>
        {
            var sound = new SoundPathSpecifier("/Audio/Effects/double_beep.ogg");
            emitter = entities.Spawn(null);
            var stream = audio.PlayPredicted(sound, emitter, null, AudioParams.Default.WithPitchScale(1.2f));
            if (stream != null)
            {
                (uid, component) = stream.Value;
                clock = entities.AddComponent<TimeDilatedAudioComponent>(uid);
                clock.Speed = 0.5f;
                playback.FrameUpdate(0f);
            }
        });

        await client.WaitAssertion(() =>
        {
            Assert.That(uid, Is.Not.EqualTo(EntityUid.Invalid));
            IAudioSource source = component;
            Assert.That(source.Pitch, Is.EqualTo(0.6f).Within(0.01f));
        });

        await client.WaitPost(() =>
        {
            clock.Speed = 1f;
            playback.FrameUpdate(0f);
        });
        await client.WaitAssertion(() =>
        {
            IAudioSource source = component;
            Assert.That(source.Pitch, Is.EqualTo(1.2f).Within(0.01f));
        });

        await client.WaitPost(() => entities.DeleteEntity(emitter));
        await pair.CleanReturnAsync();
    }
}
