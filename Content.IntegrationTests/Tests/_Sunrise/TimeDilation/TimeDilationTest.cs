using System.Numerics;
using Content.Client._Sunrise.TimeDilation;
using Content.IntegrationTests.Tests._Sunrise.ClockworkCult;
using Content.Server.Mech.Systems;
using Content.Server.Weapons.Hitscan.Components;
using Content.Server.Weapons.Ranged.Systems;
using Content.Shared._Sunrise.TimeDilation;
using Content.Shared.Atmos.Components;
using Content.Shared.CCVar;
using Content.Shared.Damage.Systems;
using Content.Shared.Maps;
using Content.Shared.Mech.Equipment.Components;
using Content.Shared.Mindshield.Components;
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
}
