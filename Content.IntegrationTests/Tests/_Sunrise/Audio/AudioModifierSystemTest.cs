using System;
using System.Numerics;
using Content.Client._Sunrise.Audio;
using Content.Shared._Sunrise.Audio;
using Robust.Client.Audio;
using Robust.Client.Graphics;
using Robust.Shared.Audio;
using Robust.Shared.GameObjects;
using Robust.Shared.Graphics;
using Robust.Shared.Map;
using Robust.Shared.Player;
using AudioComponent = Robust.Shared.Audio.Components.AudioComponent;

namespace Content.IntegrationTests.Tests._Sunrise.Audio;

[TestFixture]
public sealed class AudioModifierSystemTest
{
    [Test]
    public async Task WorldModifierDoesNotAffectGlobalOrNonGameplayAudio()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        await pair.RunTicksSync(3);

        var client = pair.Client;
        var em = client.EntMan;
        AudioModifierSystem modifiers = null!;
        AudioSystem audio = null!;
        IAudioManager manager = null!;
        IEyeManager eyes = null!;
        IEye previousEye = null!;
        EntityUid map = default;
        MapId mapId = default;
        EntityUid worldStream = default;
        EntityUid globalStream = default;
        var originalGain = 0f;

        await client.WaitPost(() =>
        {
            var existing = new System.Collections.Generic.List<EntityUid>();
            var existingQuery = em.EntityQueryEnumerator<AudioComponent>();
            while (existingQuery.MoveNext(out var existingUid, out _))
                existing.Add(existingUid);
            foreach (var existingUid in existing)
                em.DeleteEntity(existingUid);

            modifiers = client.System<AudioModifierSystem>();
            audio = client.System<AudioSystem>();
            manager = client.ResolveDependency<IAudioManager>();
            eyes = client.ResolveDependency<IEyeManager>();
            previousEye = eyes.CurrentEye;
            originalGain = manager.BaseGain;
            manager.SetMasterGain(0.75f);

            map = client.System<SharedMapSystem>().CreateMap(out mapId);
            eyes.CurrentEye = new Robust.Shared.Graphics.Eye { Position = new MapCoordinates(Vector2.Zero, mapId) };

            var worldPlaying = audio.PlayStatic(new SoundPathSpecifier("/Audio/Effects/double_beep.ogg"), Filter.Local(), new EntityCoordinates(map, new Vector2(1, 0)), false);
            var globalPlaying = audio.PlayGlobal(new SoundPathSpecifier("/Audio/Effects/double_beep.ogg"), Filter.Local(), false);
            worldStream = worldPlaying!.Value.Entity;
            globalStream = globalPlaying!.Value.Entity;

            modifiers.SetModifier("vacuum", AudioModifierEntry.Static(gain: 0.25f, occlusion: 4f, scope: AudioModifierScope.World));
        });

        await client.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(modifiers.CurrentSnapshot.World, Is.EqualTo(new AudioModifierSample(0.25f, 4f)));
                Assert.That(modifiers.CurrentSnapshot.Global, Is.EqualTo(AudioModifierSample.Identity));
                Assert.That(modifiers.GetEffectiveGain(worldStream, em.GetComponent<AudioComponent>(worldStream)),
                    Is.EqualTo(0.25f).Within(0.00001f));
                Assert.That(modifiers.GetEffectiveGain(globalStream, em.GetComponent<AudioComponent>(globalStream)),
                    Is.EqualTo(1f).Within(0.00001f));
                Assert.That(audio.GetOcclusion(new MapCoordinates(Vector2.Zero, mapId), new Vector2(1, 0), 1f),
                    Is.EqualTo(4f).Within(0.00001f));
                Assert.That(manager.BaseGain, Is.EqualTo(0.75f).Within(0.00001f));
            });
        });

        await client.WaitPost(() =>
        {
            modifiers.ClearModifiers();
            eyes.CurrentEye = previousEye;
            manager.SetMasterGain(originalGain);
            if (em.EntityExists(worldStream))
                em.DeleteEntity(worldStream);
            if (em.EntityExists(globalStream))
                em.DeleteEntity(globalStream);
            if (em.EntityExists(map))
                em.DeleteEntity(map);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task MultipleModifiersCombineAndExpire()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        await pair.RunTicksSync(3);

        var client = pair.Client;
        AudioModifierSystem modifiers = null!;

        await client.WaitPost(() =>
        {
            modifiers = client.System<AudioModifierSystem>();
            var now = client.Timing.CurTime;
            modifiers.SetModifier("vacuum", AudioModifierEntry.Static(gain: 0.5f, occlusion: 2f, scope: AudioModifierScope.World));
            modifiers.SetModifier("stun", AudioModifierEntry.Static(
                gain: 0.4f,
                occlusion: 3f,
                scope: AudioModifierScope.World,
                expiresAt: now + TimeSpan.FromSeconds(0.2)));
        });

        await client.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(modifiers.HasModifier("vacuum"), Is.True);
                Assert.That(modifiers.HasModifier("stun"), Is.True);
                Assert.That(modifiers.CurrentSnapshot.World.Gain, Is.EqualTo(0.2f).Within(0.00001f));
                Assert.That(modifiers.CurrentSnapshot.World.Occlusion, Is.EqualTo(5f).Within(0.00001f));
            });
        });

        await pair.RunTicksSync(25);
        await client.WaitPost(() => modifiers.FrameUpdate(0f));

        await client.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(modifiers.HasModifier("vacuum"), Is.True);
                Assert.That(modifiers.HasModifier("stun"), Is.False);
                Assert.That(modifiers.CurrentSnapshot.World.Gain, Is.EqualTo(0.5f).Within(0.00001f));
                Assert.That(modifiers.CurrentSnapshot.World.Occlusion, Is.EqualTo(2f).Within(0.00001f));
            });
        });

        await client.WaitPost(() => modifiers.ClearModifiers());
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ListenerEventUpdatesOnEntityAndResetsOnDetach()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        await pair.RunTicksSync(3);

        var server = pair.Server;
        var client = pair.Client;
        var em = client.EntMan;
        AudioModifierSystem modifiers = null!;
        EntityUid serverMap = default;
        EntityUid serverMob = default;
        EntityUid clientMob = default;

        await server.WaitPost(() =>
        {
            serverMap = server.System<SharedMapSystem>().CreateMap(out var mapId);
            serverMob = server.EntMan.SpawnEntity(null, new MapCoordinates(Vector2.Zero, mapId));
            server.ResolveDependency<Robust.Server.Player.IPlayerManager>().SetAttachedEntity(pair.Player!, serverMob);
        });
        await pair.RunTicksSync(5);

        await client.WaitPost(() =>
        {
            var existing = new System.Collections.Generic.List<EntityUid>();
            var existingQuery = em.EntityQueryEnumerator<AudioComponent>();
            while (existingQuery.MoveNext(out var existingUid, out _))
                existing.Add(existingUid);
            foreach (var existingUid in existing)
                em.DeleteEntity(existingUid);

            modifiers = client.System<AudioModifierSystem>();
            clientMob = client.ResolveDependency<Robust.Client.Player.IPlayerManager>().LocalEntity!.Value;
            var listenerComp = em.AddComponent<AudioModifierTestListenerComponent>(clientMob);
            listenerComp.Sample = new AudioModifierSample(0f, 6f);
            listenerComp.Scope = AudioModifierScope.World;
            modifiers.RefreshListenerModifiers();
        });

        await client.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(modifiers.CurrentSnapshot.World, Is.EqualTo(new AudioModifierSample(0f, 6f)));
                Assert.That(modifiers.CurrentSnapshot.Global, Is.EqualTo(AudioModifierSample.Identity));
            });
        });

        await server.WaitPost(() =>
        {
            server.ResolveDependency<Robust.Server.Player.IPlayerManager>().SetAttachedEntity(pair.Player!, null);
        });
        await pair.RunTicksSync(5);

        await client.WaitAssertion(() =>
        {
            Assert.That(modifiers.CurrentSnapshot, Is.EqualTo(AudioModifierSnapshot.Identity));
        });

        await server.WaitPost(() =>
        {
            if (server.EntMan.EntityExists(serverMob))
                server.EntMan.DeleteEntity(serverMob);
            if (server.EntMan.EntityExists(serverMap))
                server.EntMan.DeleteEntity(serverMap);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task IgnoreAudioModifiersComponentBypassesGameplayScope()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        await pair.RunTicksSync(3);

        var client = pair.Client;
        var em = client.EntMan;
        AudioModifierSystem modifiers = null!;
        EntityUid ignoredStream = default;

        await client.WaitPost(() =>
        {
            var existing = new System.Collections.Generic.List<EntityUid>();
            var existingQuery = em.EntityQueryEnumerator<AudioComponent>();
            while (existingQuery.MoveNext(out var existingUid, out _))
                existing.Add(existingUid);
            foreach (var existingUid in existing)
                em.DeleteEntity(existingUid);

            modifiers = client.System<AudioModifierSystem>();
            var audio = client.System<AudioSystem>();
            var playing = audio.PlayGlobal(new SoundPathSpecifier("/Audio/Effects/double_beep.ogg"), Filter.Local(), false);
            ignoredStream = playing!.Value.Entity;
            modifiers.MarkIgnored(ignoredStream);
            modifiers.SetModifier("ratvar", AudioModifierEntry.Static(gain: 0f, occlusion: 5f, scope: AudioModifierScope.Gameplay));
        });

        await client.WaitAssertion(() =>
        {
            var comp = em.GetComponent<AudioComponent>(ignoredStream);
            Assert.Multiple(() =>
            {
                Assert.That(modifiers.GetEffectiveModifier(ignoredStream, comp), Is.EqualTo(AudioModifierSample.Identity));
                Assert.That(modifiers.GetEffectiveGain(ignoredStream, comp), Is.EqualTo(1f).Within(0.00001f));
            });
        });

        await client.WaitPost(() =>
        {
            em.RemoveComponent<IgnoreAudioModifiersComponent>(ignoredStream);
        });

        await client.WaitAssertion(() =>
        {
            var comp = em.GetComponent<AudioComponent>(ignoredStream);
            Assert.That(modifiers.GetEffectiveGain(ignoredStream, comp), Is.Zero);
        });

        await client.WaitPost(() =>
        {
            em.DeleteEntity(ignoredStream);
            modifiers.ClearModifiers();
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task DecreasingGlobalOcclusionAndMarkIgnoredUpdateStreamOcclusion()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        await pair.RunTicksSync(3);

        var client = pair.Client;
        var em = client.EntMan;
        AudioModifierSystem modifiers = null!;
        EntityUid globalStream = default;

        await client.WaitPost(() =>
        {
            var existing = new System.Collections.Generic.List<EntityUid>();
            var existingQuery = em.EntityQueryEnumerator<AudioComponent>();
            while (existingQuery.MoveNext(out var existingUid, out _))
                existing.Add(existingUid);
            foreach (var existingUid in existing)
                em.DeleteEntity(existingUid);

            modifiers = client.System<AudioModifierSystem>();
            var audio = client.System<AudioSystem>();
            var playing = audio.PlayGlobal(new SoundPathSpecifier("/Audio/Effects/double_beep.ogg"), Filter.Local(), false);
            globalStream = playing!.Value.Entity;
            audio.FrameUpdate(0.1f);
            modifiers.SetModifier("global-muffle", AudioModifierEntry.Static(gain: 0.5f, occlusion: 5f, scope: AudioModifierScope.Global));
        });

        await client.WaitAssertion(() =>
        {
            var comp = em.GetComponent<AudioComponent>(globalStream);
            Assert.That(comp.Occlusion, Is.EqualTo(5f).Within(0.00001f));
            Assert.That(modifiers.GetEffectiveGain(globalStream, comp), Is.EqualTo(0.5f).Within(0.00001f));
        });

        await client.WaitPost(() =>
        {
            modifiers.SetModifier("global-muffle", AudioModifierEntry.Static(gain: 0.75f, occlusion: 2f, scope: AudioModifierScope.Global));
        });

        await client.WaitAssertion(() =>
        {
            var comp = em.GetComponent<AudioComponent>(globalStream);
            Assert.That(comp.Occlusion, Is.EqualTo(2f).Within(0.00001f));
            Assert.That(modifiers.GetEffectiveGain(globalStream, comp), Is.EqualTo(0.75f).Within(0.00001f));
        });

        await client.WaitPost(() =>
        {
            modifiers.MarkIgnored(globalStream, AudioModifierScope.World);
        });

        await client.WaitAssertion(() =>
        {
            var comp = em.GetComponent<AudioComponent>(globalStream);
            Assert.That(comp.Occlusion, Is.EqualTo(2f).Within(0.00001f));
            Assert.That(modifiers.GetEffectiveGain(globalStream, comp), Is.EqualTo(0.75f).Within(0.00001f));
        });

        await client.WaitPost(() =>
        {
            modifiers.MarkIgnored(globalStream, AudioModifierScope.Global);
        });

        await client.WaitAssertion(() =>
        {
            var comp = em.GetComponent<AudioComponent>(globalStream);
            Assert.That(comp.Occlusion, Is.Zero.Within(0.00001f));
            Assert.That(modifiers.GetEffectiveGain(globalStream, comp), Is.EqualTo(1f).Within(0.00001f));
        });

        await client.WaitPost(() =>
        {
            em.DeleteEntity(globalStream);
            modifiers.ClearModifiers();
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ContentAudioFadeUsesBaseVolumeUnderGlobalModifier()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        await pair.RunTicksSync(3);

        var client = pair.Client;
        var em = client.EntMan;
        AudioModifierSystem modifiers = null!;
        Content.Client.Audio.ContentAudioSystem contentAudio = null!;
        EntityUid stream = default;

        await client.WaitPost(() =>
        {
            var existing = new System.Collections.Generic.List<EntityUid>();
            var existingQuery = em.EntityQueryEnumerator<AudioComponent>();
            while (existingQuery.MoveNext(out var existingUid, out _))
                existing.Add(existingUid);
            foreach (var existingUid in existing)
                em.DeleteEntity(existingUid);

            modifiers = client.System<AudioModifierSystem>();
            contentAudio = client.System<Content.Client.Audio.ContentAudioSystem>();
            var audio = client.System<AudioSystem>();
            var playing = audio.PlayGlobal(new SoundPathSpecifier("/Audio/Effects/double_beep.ogg"), Filter.Local(), false);
            stream = playing!.Value.Entity;
            audio.FrameUpdate(0.1f);
            modifiers.SetModifier("silence", AudioModifierEntry.Static(gain: 0f, scope: AudioModifierScope.Global));
            contentAudio.FadeIn(stream, playing.Value.Component, duration: 1f);
            modifiers.FrameUpdate(0f);
        });

        await client.WaitAssertion(() =>
        {
            var comp = em.GetComponent<AudioComponent>(stream);
            Assert.That(comp.Params.Volume, Is.EqualTo(-32f).Within(0.001f));
            Assert.That(comp.Gain, Is.Zero);
        });

        await pair.RunTicksSync(10);

        await client.WaitAssertion(() =>
        {
            var comp = em.GetComponent<AudioComponent>(stream);
            Assert.That(comp.Params.Volume, Is.GreaterThan(-32f));
            Assert.That(float.IsFinite(comp.Params.Volume), Is.True);
            Assert.That(comp.Gain, Is.Zero);
        });

        await client.WaitPost(() =>
        {
            modifiers.ClearModifiers();
            em.DeleteEntity(stream);
        });

        await pair.CleanReturnAsync();
    }
}

[RegisterComponent]
public sealed partial class AudioModifierTestListenerComponent : Component
{
    public AudioModifierSample Sample = AudioModifierSample.Identity;
    public AudioModifierScope Scope = AudioModifierScope.World;
}

public sealed class AudioModifierTestListenerSystem : EntitySystem
{
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<AudioModifierTestListenerComponent, GetListenerAudioModifiersEvent>(OnGetModifiers);
    }

    private static void OnGetModifiers(Entity<AudioModifierTestListenerComponent> ent, ref GetListenerAudioModifiersEvent args)
    {
        args.Apply(ent.Comp.Sample, ent.Comp.Scope);
    }
}
