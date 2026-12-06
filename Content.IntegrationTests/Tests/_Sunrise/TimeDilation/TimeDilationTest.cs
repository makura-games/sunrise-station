using System.Linq;
using System.Numerics;
using Content.Client._Sunrise.TimeDilation;
using Content.IntegrationTests.Tests._Sunrise.ClockworkCult;
using Content.Server.Atmos.Components;
using Content.Server.Mech.Systems;
using Content.Server.Singularity.Components;
using Content.Server.Weapons.Hitscan.Components;
using Content.Server.Weapons.Ranged.Systems;
using Content.Shared._Sunrise.Throwing;
using Content.Shared._Sunrise.TimeDilation;
using Content.Shared.Weapons.Hitscan.Components;
using Content.Shared.Weapons.Hitscan.Events;
using Content.Shared.Weapons.Reflect;
using Content.Shared.Anomaly.Components;
using Content.Shared.Atmos.Components;
using Content.Shared.Body;
using Content.Shared.CCVar;
using Content.Shared.Damage.Systems;
using Content.Shared.Maps;
using Content.Shared.Mech.Equipment.Components;
using Content.Shared.Metabolism;
using Content.Shared.Mindshield.Components;
using Content.Shared.Movement.Components;
using Content.Shared.NPC.Prototypes;
using Content.Shared.NPC.Systems;
using Content.Shared.Throwing;
using Content.Shared.Trigger.Components;
using Content.Shared.Trigger.Systems;
using Content.Shared.Vehicle.Systems;
using Content.Shared.Weapons.Ranged.Components;
using Robust.Client.GameObjects;
using Robust.Shared.Analyzers;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Components;
using Robust.Shared.Audio.Sources;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Configuration;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;

using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Prototypes;
using Robust.Shared.Spawners;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._Sunrise.TimeDilation;

[TestFixture]
public sealed class TimeDilationTest
{
    private static readonly ProtoId<NpcFactionPrototype> ImmuneFaction = "SimpleHostile";

    [Test]
    public async Task ClockworkDomeSlowsAnomalyGravityAndMetabolism()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid dome = default, anomaly = default, organ = default;
        TimeSpan pulse = default, gravity = default, metabolism = default;

        await server.WaitAssertion(() =>
        {
            anomaly = entities.SpawnEntity("AnomalyGravity", map.GridCoords);
            var human = entities.SpawnEntity("MobHuman", map.GridCoords.Offset(Vector2.UnitX));
            organ = entities.GetComponent<BodyComponent>(human).Organs!.ContainedEntities
                .First(entities.HasComponent<MetabolizerComponent>);
            pulse = entities.GetComponent<AnomalyComponent>(anomaly).NextPulseTime;
            gravity = entities.GetComponent<GravityWellComponent>(anomaly).NextPulseTime;
            metabolism = entities.GetComponent<MetabolizerComponent>(organ).NextUpdate;
            dome = entities.SpawnEntity("SunriseClockworkTimeStopDome", map.GridCoords);
        });

        await pair.RunSeconds(0.65f);
        await server.WaitAssertion(() =>
        {
            var anomalyDelay = entities.GetComponent<AnomalyComponent>(anomaly).NextPulseTime - pulse;
            var gravityDelay = entities.GetComponent<GravityWellComponent>(anomaly).NextPulseTime - gravity;
            Assert.Multiple(() =>
            {
                Assert.That(anomalyDelay, Is.GreaterThan(TimeSpan.FromSeconds(0.4)), "Autonomous anomaly pulse");
                Assert.That(gravityDelay.TotalSeconds, Is.EqualTo(anomalyDelay.TotalSeconds).Within(0.001),
                    "The gravity well must wait for the same amount of local time without emitting an extra pulse.");
                Assert.That(entities.GetComponent<MetabolizerComponent>(organ).NextUpdate - metabolism,
                    Is.InRange(TimeSpan.FromSeconds(0.3), TimeSpan.FromSeconds(0.6)), "Organ metabolism");
            });
            pulse = entities.GetComponent<AnomalyComponent>(anomaly).NextPulseTime;
            entities.DeleteEntity(dome);
        });

        await pair.RunSeconds(0.15f);
        await server.WaitAssertion(() =>
            Assert.That(entities.GetComponent<AnomalyComponent>(anomaly).NextPulseTime, Is.EqualTo(pulse)));
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task FieldRadiusCanExpandAndCollapseAtRuntime()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var dilation = server.System<SharedTimeDilationSystem>();
        var map = await pair.CreateTestMap();
        EntityUid field = default, near = default, far = default;

        await server.WaitAssertion(() =>
        {
            field = entities.SpawnEntity(null, map.GridCoords);
            var component = entities.AddComponent<TimeDilationFieldComponent>(field);
            component.MovementSpeedMultiplier = 0.4f;
            near = entities.SpawnEntity("MobHuman", map.GridCoords.Offset(Vector2.UnitX * 0.7f));
            far = entities.SpawnEntity("MobHuman", map.GridCoords.Offset(Vector2.UnitX * 2.4f));

            dilation.SetFieldRadius(field, 3f, TimeSpan.FromSeconds(0.6));
            Assert.That(dilation.GetFieldRadius((field, component), dilation.GetFieldTime(field)), Is.Zero);
        });

        await pair.RunSeconds(0.28f);
        await server.WaitAssertion(() =>
        {
            Assert.That(entities.HasComponent<TimeDilationComponent>(near), Is.True);
            Assert.That(entities.HasComponent<TimeDilationComponent>(far), Is.False);
        });

        await pair.RunSeconds(0.4f);
        await server.WaitAssertion(() =>
        {
            Assert.That(entities.HasComponent<TimeDilationComponent>(far), Is.True);
            dilation.SetFieldRadius(field, 0f, TimeSpan.FromSeconds(0.6));
        });

        await pair.RunSeconds(0.28f);
        await server.WaitAssertion(() =>
        {
            Assert.That(entities.HasComponent<TimeDilationComponent>(far), Is.False);
            Assert.That(entities.HasComponent<TimeDilationComponent>(near), Is.True);
        });

        await pair.RunSeconds(0.4f);
        await server.WaitAssertion(() =>
        {
            Assert.That(entities.HasComponent<TimeDilationComponent>(near), Is.False);
            Assert.That(entities.EntityExists(field), Is.True);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task FieldRadiusFollowsLiveDespawnLifetime()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var dilation = server.System<SharedTimeDilationSystem>();
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var uid = entities.SpawnEntity(null, map.GridCoords);
            var field = entities.AddComponent<TimeDilationFieldComponent>(uid);
            dilation.SetFieldRadius((uid, field), 4f);
            field.ShrinkDuration = TimeSpan.FromSeconds(2);
            Assert.That(dilation.GetFieldRadius((uid, field)), Is.EqualTo(4f));

            var despawn = entities.AddComponent<TimedDespawnComponent>(uid);
            despawn.Lifetime = 1f;
            Assert.That(dilation.GetFieldRadius((uid, field)), Is.EqualTo(2f).Within(0.01));

            despawn.Lifetime = 4f;
            Assert.That(dilation.GetFieldRadius((uid, field)), Is.EqualTo(4f));
            entities.RemoveComponent<TimedDespawnComponent>(uid);
            Assert.That(dilation.GetFieldRadius((uid, field)), Is.EqualTo(4f));
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task DomeReplicatesRadiusTimelineAndShaderChanges()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var (server, client) = pair;
        var map = await pair.CreateTestMap();
        var serverDilation = server.System<SharedTimeDilationSystem>();
        var clientDilation = client.System<SharedTimeDilationSystem>();
        EntityUid dome = default;
        NetEntity netDome = default;
        TimeSpan start = default, resizedAt = default, growDuration = default, shrinkDuration = default;
        float initialRadius = 0f;

        await server.WaitAssertion(() =>
        {
            dome = server.EntMan.SpawnEntity("SunriseClockworkTimeStopDome", map.GridCoords);
            netDome = server.EntMan.GetNetEntity(dome);
            start = serverDilation.GetFieldTime(dome);
            var field = server.EntMan.GetComponent<TimeDilationFieldComponent>(dome);
            initialRadius = field.Radius;
            growDuration = field.GrowDuration;
            shrinkDuration = field.ShrinkDuration;
        });

        await pair.RunTicksSync(5);
        await client.WaitAssertion(() =>
        {
            var uid = client.EntMan.GetEntity(netDome);
            var field = client.EntMan.GetComponent<TimeDilationFieldComponent>(uid);
            Assert.That(field.Shader, Is.EqualTo("SunriseClockworkTimeDome"));
            Assert.That(clientDilation.GetFieldRadius((uid, field), start), Is.Zero);
            Assert.That(clientDilation.GetFieldRadius((uid, field), start + growDuration / 2), Is.EqualTo(initialRadius / 2).Within(0.01f));
            Assert.That(field.EndTime, Is.Not.Null);
            var end = field.EndTime!.Value;
            Assert.That(clientDilation.GetFieldRadius((uid, field), end - shrinkDuration / 2), Is.EqualTo(initialRadius / 2).Within(0.01f));
            Assert.That(clientDilation.GetFieldRadius((uid, field), end), Is.Zero);
        });

        await server.WaitPost(() =>
        {
            resizedAt = serverDilation.GetFieldTime(dome);
            serverDilation.SetFieldRadius(dome, 4f, TimeSpan.FromSeconds(0.4));
            serverDilation.SetFieldShader(dome, "unshaded");
            server.EntMan.GetComponent<TimedDespawnComponent>(dome).Lifetime = 2f;
        });

        await pair.RunTicksSync(5);
        await client.WaitAssertion(() =>
        {
            var uid = client.EntMan.GetEntity(netDome);
            var field = client.EntMan.GetComponent<TimeDilationFieldComponent>(uid);
            Assert.That(field.Shader, Is.EqualTo("unshaded"));
            Assert.That(field.ShaderUsesScreenTexture, Is.False);
            Assert.That(clientDilation.GetFieldRadius((uid, field), resizedAt + TimeSpan.FromSeconds(0.2)),
                Is.EqualTo((initialRadius + 4f) / 2).Within(0.01f));
            Assert.That(field.EndTime, Is.Not.Null);
            var end = field.EndTime!.Value;
            Assert.That((end - resizedAt).TotalSeconds, Is.EqualTo(2).Within(0.05));
            Assert.That(clientDilation.GetFieldRadius((uid, field), end - shrinkDuration / 2), Is.EqualTo(2f).Within(0.01f));
            Assert.That(clientDilation.GetFieldRadius((uid, field), end), Is.Zero);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task FieldsTrackTargetsAndApplyImmunityPerSource()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        var transform = server.System<SharedTransformSystem>();
        var factions = server.System<NpcFactionSystem>();
        EntityUid target = default, shielded = default, allied = default, projectile = default, wideField = default;

        await server.WaitAssertion(() =>
        {
            var origin = map.GridCoords;
            target = em.SpawnEntity("MobHuman", origin);
            shielded = em.SpawnEntity("MobHuman", origin.Offset(Vector2.UnitX));
            allied = em.SpawnEntity("MobHuman", origin.Offset(-Vector2.UnitX));
            projectile = em.SpawnEntity("BulletPistol", origin.Offset(-Vector2.UnitY));
            em.AddComponent<MindShieldComponent>(shielded);
            factions.AddFaction(allied, ImmuneFaction);

            var selectiveField = em.SpawnEntity(null, origin);
            var selective = em.AddComponent<TimeDilationFieldComponent>(selectiveField);
            selective.Radius = 2.5f;
            selective.MovementSpeedMultiplier = 0.2f;
            selective.ProjectileSpeedMultiplier = 0.25f;
            selective.MovementImmunity = new TimeDilationFieldImmunity
            {
                Whitelist = new() { Components = ["MindShield"] },
                Factions = [ImmuneFaction],
            };
            selective.ProjectileImmunity = new TimeDilationFieldImmunity
            {
                Whitelist = new() { Components = ["Projectile"] },
            };

            wideField = em.SpawnEntity(null, origin);
            var wide = em.AddComponent<TimeDilationFieldComponent>(wideField);
            wide.Radius = 3f;
            wide.MovementSpeedMultiplier = 0.6f;
            wide.ProjectileSpeedMultiplier = 0.5f;
        });

        await pair.RunSeconds(0.15f);

        await server.WaitAssertion(() =>
        {
            Assert.That(em.GetComponent<TimeDilationComponent>(target).Movement, Is.EqualTo(0.2f));
            Assert.That(em.GetComponent<TimeDilationComponent>(shielded).Movement, Is.EqualTo(0.6f));
            Assert.That(em.GetComponent<TimeDilationComponent>(allied).Movement, Is.EqualTo(0.6f));
            Assert.That(em.GetComponent<TimeDilationComponent>(projectile).ProjectileSpeed, Is.EqualTo(0.5f));

            em.RemoveComponent<TimeDilationFieldComponent>(wideField);
            Assert.That(em.HasComponent<TimeDilationComponent>(shielded), Is.False);
            Assert.That(em.HasComponent<TimeDilationComponent>(allied), Is.False);
            Assert.That(em.HasComponent<TimeDilationComponent>(projectile), Is.False);
            Assert.That(em.GetComponent<TimeDilationComponent>(target).Movement, Is.EqualTo(0.2f));
            transform.SetCoordinates(target, map.GridCoords.Offset(new Vector2(6f, 0f)));
        });

        await pair.RunSeconds(0.15f);
        await server.WaitAssertion(() => Assert.That(em.HasComponent<TimeDilationComponent>(target), Is.False));
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task TwoIndependentSourcesComposeAndExpire()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var time = server.ResolveDependency<IGameTiming>();
        var dilation = server.System<SharedTimeDilationSystem>();
        var physics = server.System<SharedPhysicsSystem>();
        var map = await pair.CreateTestMap();
        EntityUid target = default, strong = default, weak = default;
        PhysicsComponent body = default!;

        await server.WaitAssertion(() =>
        {
            target = em.SpawnEntity("Crowbar", map.GridCoords);
            strong = em.SpawnEntity(null, map.GridCoords);
            weak = em.SpawnEntity(null, map.GridCoords);
            body = em.GetComponent<PhysicsComponent>(target);
            physics.SetLinearVelocity(target, new Vector2(4f, 0f), body: body);

            dilation.Apply(target, strong, time.CurTime + TimeSpan.FromSeconds(0.15), new(0f, 0f, 0f));
            dilation.Apply(target, weak, time.CurTime + TimeSpan.FromSeconds(3), new(0.6f, 0.4f, 0.5f));

            var effect = em.GetComponent<TimeDilationComponent>(target);
            Assert.That(effect.Movement, Is.Zero);
            Assert.That(effect.MeleeAttackRate, Is.Zero);
            Assert.That(body.BodyType, Is.EqualTo(BodyType.Static));
        });

        await pair.RunSeconds(0.25f);

        await server.WaitAssertion(() =>
        {
            var effect = em.GetComponent<TimeDilationComponent>(target);
            Assert.That(effect.Movement, Is.EqualTo(0.6f));
            Assert.That(effect.MeleeAttackRate, Is.EqualTo(0.4f));
            Assert.That(effect.ProjectileSpeed, Is.EqualTo(0.5f));
            Assert.That(body.BodyType, Is.Not.EqualTo(BodyType.Static));

            physics.SetLinearVelocity(target, new Vector2(-1f, 0.5f), body: body);
            physics.SetAngularVelocity(target, -2f, body: body);
            dilation.Apply(target, strong, time.CurTime + TimeSpan.FromSeconds(1), new(1f, 1f, 0f));
            Assert.That(body.BodyType, Is.EqualTo(BodyType.Static));
            dilation.RemoveSource(target, strong);
            Assert.That(body.LinearVelocity, Is.EqualTo(new Vector2(-1f, 0.5f)));
            Assert.That(body.AngularVelocity, Is.EqualTo(-2f));

            dilation.RemoveSource(target, weak);
            Assert.That(em.HasComponent<TimeDilationComponent>(target), Is.False);
            Assert.That(em.HasComponent<TimeDilatedPhysicsComponent>(target), Is.False);
            Assert.That(body.LinearVelocity, Is.EqualTo(new Vector2(-2f, 1f)));
            Assert.That(body.AngularVelocity, Is.EqualTo(-4f));
        });

        await pair.CleanReturnAsync();
    }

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

        await server.WaitAssertion(() =>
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
            second = SpawnField(0f);
        });

        await pair.RunSeconds(0.2f);
        await server.WaitAssertion(() =>
        {
            var clock = entities.GetComponent<TimeDilatedAudioComponent>(attached);
            Assert.That(clock.Speed, Is.Zero);
            Assert.That(entities.GetComponent<TimedDespawnComponent>(attached).Lifetime, Is.EqualTo(remaining).Within(0.01f));
            frozenDelay = clock.GetDelay(timing.CurTime);
            transforms.SetCoordinates(source, map.GridCoords.Offset(5f * Vector2.UnitX));
        });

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

        await client.WaitAssertion(() =>
        {
            var sound = new SoundPathSpecifier("/Audio/Effects/double_beep.ogg");
            var emitter = entities.Spawn(null);
            var stream = audio.PlayPredicted(sound, emitter, null, AudioParams.Default.WithPitchScale(1.2f));
            Assert.That(stream, Is.Not.Null);
            var (uid, component) = stream!.Value;
            IAudioSource source = component;
            var clock = entities.AddComponent<TimeDilatedAudioComponent>(uid);
            clock.Speed = 0.5f;

            playback.FrameUpdate(0f);
            Assert.That(source.Pitch, Is.EqualTo(0.6f).Within(0.01f));

            clock.Speed = 1f;
            playback.FrameUpdate(0f);
            Assert.That(source.Pitch, Is.EqualTo(1.2f).Within(0.01f));
            entities.DeleteEntity(emitter);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task SlowedBeamLoopsVisibleRsiFrames()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var client = pair.Client;
        var entities = client.EntMan;
        var visuals = client.System<TimeDilatedHitscanVisualSystem>();
        var sprites = client.System<SpriteSystem>();

        await client.WaitAssertion(() =>
        {
            var uid = entities.Spawn("SunriseTimeDilatedHitscanPulse");
            var pulse = entities.GetComponent<TimeDilatedHitscanComponent>(uid);
            pulse.Sprite = new SpriteSpecifier.Rsi(new ResPath("Objects/Weapons/Guns/Projectiles/projectiles.rsi"), "beam");
            pulse.TimeScale = 0.04f;

            AfterAutoHandleStateEvent state = default;
            entities.EventBus.RaiseComponentEvent(uid, pulse, ref state);

            Assert.That(sprites.TryGetLayer(uid, 0, out var layer, false), Is.True);
            Assert.That(layer!.AutoAnimated, Is.False);
            var firstFrame = layer.AnimationFrame;
            var sawDifferentFrame = false;
            for (var i = 0; i < 80; i++)
            {
                visuals.FrameUpdate(0.025f);
                Assert.That(layer.AnimationFrame, Is.InRange(1, 4));
                sawDifferentFrame |= layer.AnimationFrame != firstFrame;
            }

            Assert.That(sawDifferentFrame, Is.True);
            var currentFrame = layer.AnimationFrame;
            pulse.TimeScale = 0f;
            visuals.FrameUpdate(1f);
            Assert.That(layer.AnimationFrame, Is.EqualTo(currentFrame));

            entities.DeleteEntity(uid);
        });

        await pair.CleanReturnAsync();
    }

    [TestCase(0f)]
    [TestCase(0.25f)]
    public async Task FieldsSlowActiveTimersAndDespawnWithoutExtendingEmitters(float speed)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        var trigger = server.System<TriggerSystem>();
        var transform = server.System<SharedTransformSystem>();
        EntityUid field = default, overlapping = default, box = default, onFloor = default;
        EntityUid inFlight = default, contained = default, effect = default;

        await server.WaitAssertion(() =>
        {
            var center = map.GridCoords;
            ClockworkTestSetup.EnsureFloor(server.System<SharedMapSystem>(),
                server.ResolveDependency<ITileDefinitionManager>(), map.Grid, center, 8);
            field = SpawnField(center);
            overlapping = SpawnField(center.Offset(Vector2.UnitY));

            box = em.SpawnEntity("CrateGeneric", center);
            onFloor = Arm(center.Offset(-Vector2.UnitX));
            inFlight = Arm(center.Offset(new Vector2(-1f, -1f)));
            Assert.That(server.System<ThrowingSystem>().TryThrow(inFlight, 8f * Vector2.UnitX, doSpin: false), Is.True);
            contained = Arm(center);
            var containers = server.System<SharedContainerSystem>();
            var storage = containers.EnsureContainer<Container>(box, "test-timer");
            Assert.That(containers.Insert(contained, storage), Is.True);

            effect = em.SpawnEntity(null, center);
            em.AddComponent<TimedDespawnComponent>(effect).Lifetime = 0.6f;
        });

        await pair.RunSeconds(0.8f);
        await server.WaitAssertion(() =>
        {
            var remaining = 0.6f - 0.8f * speed;
            Assert.That(trigger.GetRemainingTime(onFloor)?.TotalSeconds, Is.EqualTo(remaining).Within(0.04));
            Assert.That(trigger.GetRemainingTime(inFlight)?.TotalSeconds, Is.EqualTo(remaining).Within(0.04));
            Assert.That(em.HasComponent<ThrownItemComponent>(inFlight), Is.True);
            Assert.That(trigger.GetRemainingTime(contained)?.TotalSeconds, Is.EqualTo(remaining).Within(0.04));
            Assert.That(em.GetComponent<TimedDespawnComponent>(effect).Lifetime, Is.EqualTo(remaining).Within(0.04f));
            Assert.That(em.HasComponent<TimeDilatedPhysicsComponent>(onFloor), Is.False);
            transform.SetCoordinates(box, map.GridCoords.Offset(6f * Vector2.UnitX));
        });

        await pair.RunSeconds(0.3f);
        await server.WaitAssertion(() =>
        {
            Assert.That(em.EntityExists(field), Is.False);
            Assert.That(em.EntityExists(overlapping), Is.False);
            Assert.That(trigger.GetRemainingTime(contained), Is.LessThan(trigger.GetRemainingTime(onFloor)));
        });

        await pair.RunSeconds(0.7f);
        await server.WaitAssertion(() =>
        {
            Assert.That(em.HasComponent<ActiveTimerTriggerComponent>(onFloor), Is.False);
            Assert.That(em.HasComponent<ActiveTimerTriggerComponent>(inFlight), Is.False);
            Assert.That(em.HasComponent<ActiveTimerTriggerComponent>(contained), Is.False);
            Assert.That(em.EntityExists(effect), Is.False);
        });

        await pair.CleanReturnAsync();

        EntityUid SpawnField(EntityCoordinates position)
        {
            var uid = em.SpawnEntity(null, position);
            var component = em.AddComponent<TimeDilationFieldComponent>(uid);
            component.Radius = 2.5f;
            component.ProjectileSpeedMultiplier = speed;
            em.AddComponent<TimedDespawnComponent>(uid).Lifetime = 1f;
            return uid;
        }

        EntityUid Arm(EntityCoordinates position)
        {
            var uid = em.SpawnEntity("Crowbar", position);
            var timer = em.AddComponent<TimerTriggerComponent>(uid);
            timer.Delay = TimeSpan.FromSeconds(0.6);
            timer.Popup = null;
            Assert.That(trigger.ActivateTimerTrigger((uid, timer)), Is.True);
            return uid;
        }
    }

    [Test]
    public async Task ImmolationBeamOutlivesThePredictedAmmoAndIgnitesItsTarget()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        var guns = server.System<GunSystem>();
        var damage = server.System<DamageableSystem>();
        EntityUid dome = default, target = default, pulse = default, payload = default;

        await server.WaitAssertion(() =>
        {
            var center = map.GridCoords;
            ClockworkTestSetup.EnsureFloor(server.System<SharedMapSystem>(),
                server.ResolveDependency<ITileDefinitionManager>(), map.Grid, center, 7);
            var mech = em.SpawnEntity("MechGygaxBattery", center.Offset(-4f * Vector2.UnitX));
            var gun = em.SpawnEntity("WeaponMechCombatImmolationGun", center.Offset(-4f * Vector2.UnitX));
            var pilot = em.SpawnEntity("MobHuman", center.Offset(new Vector2(-4f, 1f)));
            server.System<MechSystem>().InsertEquipment(mech, gun);
            Assert.That(em.GetComponent<MechEquipmentComponent>(gun).EquipmentOwner, Is.EqualTo(mech));
            Assert.That(server.System<VehicleSystem>().TryEnter(mech, pilot), Is.True);

            dome = em.SpawnEntity(null, center);
            var field = em.AddComponent<TimeDilationFieldComponent>(dome);
            field.Radius = 2f;
            field.ProjectileSpeedMultiplier = 0f;
            var targetCoords = center.Offset(3f * Vector2.UnitX);
            target = em.SpawnEntity("MobHuman", targetCoords);
            // Разгерметизация тестовой карты также наносит Heat.
            em.RemoveComponent<BarotraumaComponent>(target);

            Assert.That(guns.AttemptShoot(pilot, (gun, em.GetComponent<GunComponent>(gun)), targetCoords, target), Is.True);
            var query = em.EntityQueryEnumerator<TimeDilatedHitscanComponent>();
            Assert.That(query.MoveNext(out pulse, out var state), Is.True);
            Assert.That(state!.TimeScale, Is.Zero);
        });

        await pair.RunSeconds(0.3f);
        await server.WaitAssertion(() =>
        {
            Assert.That(em.EntityExists(pulse), Is.True);
            var heat = damage.GetAllDamage(target).DamageDict.TryGetValue("Heat", out var value) ? value.Float() : 0f;
            Assert.That(heat, Is.Zero);
            var effects = em.AllEntityQueryEnumerator<HitscanIgniteComponent>();
            Assert.That(effects.MoveNext(out payload, out var ignition), Is.True);
            // Убираем случайность штатного эффекта поджога для проверки отложенного попадания.
            ignition!.IgniteChance = 1f;
            em.DeleteEntity(dome);
        });

        await pair.RunSeconds(0.1f);
        await server.WaitAssertion(() =>
        {
            Assert.That(em.EntityExists(pulse), Is.False);
            Assert.That(em.EntityExists(payload), Is.False);
            Assert.That(damage.GetAllDamage(target).DamageDict["Heat"].Float(), Is.GreaterThan(0f));
            Assert.That(em.GetComponent<FlammableComponent>(target).FireStacks, Is.GreaterThan(0f));
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ReflectedHitscanKeepsOnlyUnspentRange()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var map = await pair.CreateTestMap();
        var dilation = server.System<SharedTimeDilationSystem>();

        await server.WaitAssertion(() =>
        {
            var center = map.GridCoords;
            ClockworkTestSetup.EnsureFloor(server.System<SharedMapSystem>(),
                server.ResolveDependency<ITileDefinitionManager>(), map.Grid, center, 5);
            var field = entities.AddComponent<TimeDilationFieldComponent>(entities.SpawnEntity(null, center));
            field.Radius = 8f;
            field.ProjectileSpeedMultiplier = 0.5f;

            var wall = entities.SpawnEntity("WallSolid", center.Offset(2f * Vector2.UnitX));
            var reflector = entities.AddComponent<ReflectComponent>(wall);
            reflector.ReflectProb = 1f;
            reflector.Spread = Angle.Zero;

            var gun = entities.SpawnEntity(null, center);
            var hitscan = entities.SpawnEntity("RedLaser", MapCoordinates.Nullspace);
            entities.GetComponent<HitscanBasicRaycastComponent>(hitscan).MaxDistance = 4f;
            var trace = new HitscanTraceEvent { FromCoordinates = center, ShotDirection = Vector2.UnitX, Gun = gun };
            entities.EventBus.RaiseLocalEvent(hitscan, ref trace);
            dilation.Update(1f);

            var reflected = entities.EntityQuery<TimeDilatedHitscanComponent>()
                .Single(pulse => !entities.IsQueuedForDeletion(pulse.Owner));
            Assert.That(reflected.RemainingDistance, Is.InRange(2f, 3f));
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task RethrownSlidingItemScalesOnlyNewImpulse()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var map = await pair.CreateTestMap();
        var physics = server.System<SharedPhysicsSystem>();
        var dilation = server.System<SharedTimeDilationSystem>();
        var throwing = server.System<ThrowingSystem>();
        var timing = server.ResolveDependency<IGameTiming>();

        await server.WaitAssertion(() =>
        {
            var uid = entities.SpawnEntity("Crowbar", map.GridCoords);
            var source = entities.SpawnEntity(null, map.GridCoords);
            entities.AddComponent<SlidingThrownItemComponent>(uid);
            physics.SetLinearVelocity(uid, 4f * Vector2.UnitX);
            dilation.Apply(uid, source, timing.CurTime + TimeSpan.FromSeconds(3), new(1f, 1f, 0.25f));

            Assert.That(throwing.TryThrow(uid, Vector2.UnitX, baseThrowSpeed: 8f, doSpin: false), Is.True);
            var body = entities.GetComponent<PhysicsComponent>(uid);
            Assert.That(body.LinearVelocity.X, Is.EqualTo(3f).Within(0.01));
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task SlowedThrowKeepsItsFlightDistance()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        var config = server.ResolveDependency<IConfigurationManager>();
        var timing = server.ResolveDependency<IGameTiming>();
        var transforms = server.System<SharedTransformSystem>();
        var throwing = server.System<ThrowingSystem>();
        var dilation = server.System<SharedTimeDilationSystem>();
        var controlOrigin = map.GridCoords;
        var slowedOrigin = controlOrigin.Offset(2f * Vector2.UnitY);
        EntityUid slowed = default, normal = default;
        TimeSpan start = default, end = default;
        float controlDistance = 0f;
        float initialFriction = 0f;

        float Distance(EntityUid uid, EntityCoordinates origin) =>
            transforms.GetMapCoordinates(uid).Position.X - transforms.ToMapCoordinates(origin).Position.X;

        await server.WaitAssertion(() =>
        {
            ClockworkTestSetup.EnsureFloor(server.System<SharedMapSystem>(),
                server.ResolveDependency<ITileDefinitionManager>(), map.Grid, controlOrigin, 10);
            initialFriction = config.GetCVar(CCVars.AirFriction);
            config.SetCVar(CCVars.AirFriction, 1f);
            normal = em.SpawnEntity("Crowbar", controlOrigin);
            slowed = em.SpawnEntity("Crowbar", slowedOrigin);
            var source = em.SpawnEntity(null, slowedOrigin);
            Assert.That(throwing.TryThrow(normal, 8f * Vector2.UnitX, doSpin: false), Is.True);
            Assert.That(throwing.TryThrow(slowed, 8f * Vector2.UnitX, doSpin: false), Is.True);
            var thrown = em.GetComponent<ThrownItemComponent>(slowed);
            start = thrown.ThrownTime!.Value;
            end = thrown.LandTime!.Value;
            dilation.Apply(slowed, source, timing.CurTime + TimeSpan.FromSeconds(8), new(1f, 1f, 0.25f));
        });

        await pair.RunSeconds(0.6f);
        await server.WaitAssertion(() => controlDistance = Distance(normal, controlOrigin));

        await pair.RunSeconds(1.8f);
        await server.WaitAssertion(() =>
        {
            var thrown = em.GetComponent<ThrownItemComponent>(slowed);
            Assert.That(thrown.ThrownTime, Is.EqualTo(start));
            Assert.That(thrown.LandTime, Is.EqualTo(end));
            Assert.That((ThrownItemSystem.GetFlightTime(thrown, timing.CurTime) - start).TotalSeconds, Is.EqualTo(0.6d).Within(0.03d));
            Assert.That(controlDistance, Is.GreaterThan(3f));
            Assert.That(Distance(slowed, slowedOrigin), Is.EqualTo(controlDistance).Within(0.25f));
        });

        await pair.RunSeconds(1.8f);
        await server.WaitAssertion(() =>
        {
            config.SetCVar(CCVars.AirFriction, initialFriction);
            Assert.That(em.HasComponent<ThrownItemComponent>(slowed), Is.False);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// Проверяет, что управляемое поле замедления не передаёт клиенту короткий ExpiresAt (чтобы скорость не сбрасывалась
    /// в окне клиентского предикта при пинге) и корректно снимает замедление после удаления поля.
    /// </summary>
    [Test]
    public async Task FieldKeepsClientMovementSlowedWithoutExpiringInPrediction()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var (server, client) = pair;
        var map = await pair.CreateTestMap();
        EntityUid human = default, dome = default;
        NetEntity netHuman = default;
        GameTick initialModifiedTick = default;

        await server.WaitAssertion(() =>
        {
            human = server.EntMan.SpawnEntity("MobHuman", map.GridCoords);
            netHuman = server.EntMan.GetNetEntity(human);
            dome = server.EntMan.SpawnEntity("SunriseClockworkTimeStopDome", map.GridCoords);
        });

        await pair.RunSeconds(0.15f);
        await server.WaitAssertion(() =>
        {
            var dilation = server.EntMan.GetComponent<TimeDilationComponent>(human);
            Assert.That(dilation.Movement, Is.EqualTo(0.15f).Within(0.001f));
            Assert.That(dilation.ExpiresAt, Is.Null);
            initialModifiedTick = dilation.LastModifiedTick;
        });

        await client.WaitAssertion(() =>
        {
            var uid = client.EntMan.GetEntity(netHuman);
            var dilation = client.EntMan.GetComponent<TimeDilationComponent>(uid);
            var speed = client.EntMan.GetComponent<MovementSpeedModifierComponent>(uid);
            Assert.That(dilation.ExpiresAt, Is.Null);
            Assert.That(speed.WalkSpeedModifier, Is.LessThan(0.5f));
            Assert.That(speed.SprintSpeedModifier, Is.LessThan(0.5f));
        });

        // Прогоняем дольше бывшего RefreshDuration (0.25 с): компонент не должен грязниться заново и сбрасываться на клиенте.
        await pair.RunSeconds(0.4f);
        await server.WaitAssertion(() =>
        {
            var dilation = server.EntMan.GetComponent<TimeDilationComponent>(human);
            Assert.That(dilation.LastModifiedTick, Is.EqualTo(initialModifiedTick));
        });

        await client.WaitAssertion(() =>
        {
            var uid = client.EntMan.GetEntity(netHuman);
            var dilation = client.EntMan.GetComponent<TimeDilationComponent>(uid);
            var speed = client.EntMan.GetComponent<MovementSpeedModifierComponent>(uid);
            Assert.That(dilation.ExpiresAt, Is.Null);
            Assert.That(speed.WalkSpeedModifier, Is.LessThan(0.5f));
            Assert.That(speed.SprintSpeedModifier, Is.LessThan(0.5f));
        });

        await server.WaitPost(() => server.EntMan.DeleteEntity(dome));
        await pair.RunTicksSync(5);
        await client.WaitAssertion(() =>
        {
            var uid = client.EntMan.GetEntity(netHuman);
            Assert.That(client.EntMan.HasComponent<TimeDilationComponent>(uid), Is.False);
            var speed = client.EntMan.GetComponent<MovementSpeedModifierComponent>(uid);
            Assert.That(speed.WalkSpeedModifier, Is.GreaterThanOrEqualTo(0.99f));
            Assert.That(speed.SprintSpeedModifier, Is.GreaterThanOrEqualTo(0.99f));
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// Проверяет, что сущность с иммунитетом к замедлению движения не замедляется как брошенный объект при прыжке/броске в поле.
    /// </summary>
    [Test]
    public async Task MovementImmuneMobIsNotSlowedWhenThrownInField()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        var throwing = server.System<ThrowingSystem>();
        var factions = server.System<NpcFactionSystem>();
        EntityUid immuneMob = default, normalMob = default, ghost = default;

        await server.WaitAssertion(() =>
        {
            ClockworkTestSetup.EnsureFloor(server.System<SharedMapSystem>(),
                server.ResolveDependency<ITileDefinitionManager>(), map.Grid, map.GridCoords, 6);
            var fieldUid = em.SpawnEntity(null, map.GridCoords);
            var field = em.AddComponent<TimeDilationFieldComponent>(fieldUid);
            field.Radius = 6f;
            field.MovementSpeedMultiplier = 0.15f;
            field.ProjectileSpeedMultiplier = 0.04f;
            field.MovementImmunity = new TimeDilationFieldImmunity { Factions = { ImmuneFaction } };

            immuneMob = em.SpawnEntity("MobHuman", map.GridCoords);
            factions.AddFaction(immuneMob, ImmuneFaction);
            normalMob = em.SpawnEntity("MobHuman", map.GridCoords.Offset(Vector2.UnitY));
            ghost = em.SpawnEntity("MobObserver", map.GridCoords);

            Assert.That(throwing.TryThrow(immuneMob, 6f * Vector2.UnitX, doSpin: false), Is.True);
            Assert.That(throwing.TryThrow(normalMob, 6f * Vector2.UnitX, doSpin: false), Is.True);
        });

        await pair.RunSeconds(0.15f);
        await server.WaitAssertion(() =>
        {
            Assert.That(em.HasComponent<TimeDilationComponent>(immuneMob), Is.False);
            Assert.That(em.HasComponent<TimeDilatedPhysicsComponent>(immuneMob), Is.False);
            Assert.That(em.HasComponent<TimeDilationComponent>(ghost), Is.False);
            Assert.That(em.HasComponent<TimeDilationComponent>(normalMob), Is.True);
            Assert.That(em.HasComponent<TimeDilatedPhysicsComponent>(normalMob), Is.True);
        });

        await pair.CleanReturnAsync();
    }
}
