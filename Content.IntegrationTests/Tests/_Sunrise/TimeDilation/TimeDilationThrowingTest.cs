using System;
using System.Numerics;
using Content.Shared._Sunrise.Throwing;
using Content.Shared._Sunrise.TimeDilation;
using Content.Shared.CCVar;
using Content.Shared.Maps;
using Content.Shared.NPC.Prototypes;
using Content.Shared.NPC.Systems;
using Content.Shared.Throwing;
using Content.Shared.Trigger.Components;
using Content.Shared.Trigger.Systems;
using Robust.Shared.Configuration;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Prototypes;
using Robust.Shared.Spawners;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests._Sunrise.TimeDilation;

[TestFixture]
public sealed class TimeDilationThrowingTest
{
    private static readonly ProtoId<NpcFactionPrototype> ImmuneFaction = "SimpleHostile";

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
        var thrown = false;
        var inserted = false;

        await server.WaitPost(() =>
        {
            var center = map.GridCoords;
            SunriseTestHelpers.EnsureFloor(
                server.System<SharedMapSystem>(),
                server.ResolveDependency<ITileDefinitionManager>(),
                map.Grid,
                center,
                8);
            field = SpawnField(center);
            overlapping = SpawnField(center.Offset(Vector2.UnitY));

            box = em.SpawnEntity("CrateGeneric", center);
            onFloor = Arm(center.Offset(-Vector2.UnitX));
            inFlight = Arm(center.Offset(new Vector2(-1f, -1f)));
            thrown = server.System<ThrowingSystem>().TryThrow(inFlight, 8f * Vector2.UnitX, doSpin: false);
            contained = Arm(center);
            var containers = server.System<SharedContainerSystem>();
            var storage = containers.EnsureContainer<Container>(box, "test-timer");
            inserted = containers.Insert(contained, storage);

            effect = em.SpawnEntity(null, center);
            em.AddComponent<TimedDespawnComponent>(effect).Lifetime = 0.6f;
        });

        await server.WaitAssertion(() =>
        {
            Assert.That(thrown, Is.True);
            Assert.That(inserted, Is.True);
        });

        await pair.RunSeconds(0.8f);
        await server.WaitAssertion(() =>
        {
            var remaining = 0.6f - 0.8f * speed;
            Assert.Multiple(() =>
            {
                Assert.That(trigger.GetRemainingTime(onFloor)?.TotalSeconds, Is.EqualTo(remaining).Within(0.04));
                Assert.That(trigger.GetRemainingTime(inFlight)?.TotalSeconds, Is.EqualTo(remaining).Within(0.04));
                Assert.That(em.HasComponent<ThrownItemComponent>(inFlight), Is.True);
                Assert.That(trigger.GetRemainingTime(contained)?.TotalSeconds, Is.EqualTo(remaining).Within(0.04));
                Assert.That(em.GetComponent<TimedDespawnComponent>(effect).Lifetime, Is.EqualTo(remaining).Within(0.04f));
                Assert.That(em.HasComponent<TimeDilatedPhysicsComponent>(onFloor), Is.False);
            });
        });

        await server.WaitPost(() => transform.SetCoordinates(box, map.GridCoords.Offset(6f * Vector2.UnitX)));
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
            Assert.Multiple(() =>
            {
                Assert.That(em.HasComponent<ActiveTimerTriggerComponent>(onFloor), Is.False);
                Assert.That(em.HasComponent<ActiveTimerTriggerComponent>(inFlight), Is.False);
                Assert.That(em.HasComponent<ActiveTimerTriggerComponent>(contained), Is.False);
                Assert.That(em.EntityExists(effect), Is.False);
            });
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
            trigger.ActivateTimerTrigger((uid, timer));
            return uid;
        }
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
        EntityUid uid = default;
        var thrown = false;

        await server.WaitPost(() =>
        {
            uid = entities.SpawnEntity("Crowbar", map.GridCoords);
            var source = entities.SpawnEntity(null, map.GridCoords);
            entities.AddComponent<SlidingThrownItemComponent>(uid);
            physics.SetLinearVelocity(uid, 4f * Vector2.UnitX);
            dilation.Apply(uid, source, timing.CurTime + TimeSpan.FromSeconds(3), new(1f, 1f, 0.25f));
            thrown = throwing.TryThrow(uid, Vector2.UnitX, baseThrowSpeed: 8f, doSpin: false);
        });

        await server.WaitAssertion(() =>
        {
            Assert.That(thrown, Is.True);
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
        var initialFriction = config.GetCVar(CCVars.AirFriction);

        float Distance(EntityUid uid, EntityCoordinates origin) =>
            transforms.GetMapCoordinates(uid).Position.X - transforms.ToMapCoordinates(origin).Position.X;

        try
        {
            var threwNormal = false;
            var threwSlowed = false;
            await server.WaitPost(() =>
            {
                SunriseTestHelpers.EnsureFloor(
                    server.System<SharedMapSystem>(),
                    server.ResolveDependency<ITileDefinitionManager>(),
                    map.Grid,
                    controlOrigin,
                    10);
                config.SetCVar(CCVars.AirFriction, 1f);
                normal = em.SpawnEntity("Crowbar", controlOrigin);
                slowed = em.SpawnEntity("Crowbar", slowedOrigin);
                var source = em.SpawnEntity(null, slowedOrigin);
                threwNormal = throwing.TryThrow(normal, 8f * Vector2.UnitX, doSpin: false);
                threwSlowed = throwing.TryThrow(slowed, 8f * Vector2.UnitX, doSpin: false);
                var thrown = em.GetComponent<ThrownItemComponent>(slowed);
                start = thrown.ThrownTime!.Value;
                end = thrown.LandTime!.Value;
                dilation.Apply(slowed, source, timing.CurTime + TimeSpan.FromSeconds(8), new(1f, 1f, 0.25f));
            });

            await server.WaitAssertion(() =>
            {
                Assert.That(threwNormal, Is.True);
                Assert.That(threwSlowed, Is.True);
            });

            await pair.RunSeconds(0.6f);
            await server.WaitPost(() => controlDistance = Distance(normal, controlOrigin));

            await pair.RunSeconds(1.8f);
            await server.WaitAssertion(() =>
            {
                var thrown = em.GetComponent<ThrownItemComponent>(slowed);
                Assert.That(thrown.ThrownTime, Is.EqualTo(start));
                Assert.That(thrown.LandTime, Is.EqualTo(end));
                Assert.That((ThrownItemSystem.GetFlightTime(thrown, timing.CurTime) - start).TotalSeconds,
                    Is.EqualTo(0.6d).Within(0.03d));
                Assert.That(controlDistance, Is.GreaterThan(3f));
                Assert.That(Distance(slowed, slowedOrigin), Is.EqualTo(controlDistance).Within(0.25f));
            });

            await pair.RunSeconds(1.8f);
            await server.WaitAssertion(() => Assert.That(em.HasComponent<ThrownItemComponent>(slowed), Is.False));
        }
        finally
        {
            await server.WaitPost(() => config.SetCVar(CCVars.AirFriction, initialFriction));
        }

        await pair.CleanReturnAsync();
    }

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
        bool threwImmune = false, threwNormal = false;

        await server.WaitPost(() =>
        {
            SunriseTestHelpers.EnsureFloor(
                server.System<SharedMapSystem>(),
                server.ResolveDependency<ITileDefinitionManager>(),
                map.Grid,
                map.GridCoords,
                6);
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

            threwImmune = throwing.TryThrow(immuneMob, 6f * Vector2.UnitX, doSpin: false);
            threwNormal = throwing.TryThrow(normalMob, 6f * Vector2.UnitX, doSpin: false);
        });

        await server.WaitAssertion(() =>
        {
            Assert.That(threwImmune, Is.True);
            Assert.That(threwNormal, Is.True);
        });

        await pair.RunSeconds(0.15f);
        await server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(em.HasComponent<TimeDilationComponent>(immuneMob), Is.False);
                Assert.That(em.HasComponent<TimeDilatedPhysicsComponent>(immuneMob), Is.False);
                Assert.That(em.HasComponent<TimeDilationComponent>(ghost), Is.False);
                Assert.That(em.HasComponent<TimeDilationComponent>(normalMob), Is.True);
                Assert.That(em.HasComponent<TimeDilatedPhysicsComponent>(normalMob), Is.True);
            });
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ThrownItemClearsDilationWhenMovingToAnotherMap()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        var otherMap = await pair.CreateTestMap();
        var transforms = server.System<SharedTransformSystem>();
        var throwing = server.System<ThrowingSystem>();
        EntityUid item = default;
        var thrown = false;

        await server.WaitPost(() =>
        {
            var fieldEntity = em.SpawnEntity(null, map.GridCoords);
            var field = em.AddComponent<TimeDilationFieldComponent>(fieldEntity);
            field.Radius = 3f;
            field.ProjectileSpeedMultiplier = 0f;
            item = em.SpawnEntity("Crowbar", map.GridCoords);
            thrown = throwing.TryThrow(item, new Vector2(6f, 0f));
        });

        await server.WaitAssertion(() => Assert.That(thrown, Is.True));

        await pair.RunSeconds(0.25f);
        await server.WaitAssertion(() =>
        {
            Assert.That(em.HasComponent<TimeDilatedPhysicsComponent>(item), Is.True);
            Assert.That(em.HasComponent<ThrownItemComponent>(item), Is.True);
            Assert.That(em.GetComponent<PhysicsComponent>(item).BodyType, Is.EqualTo(Robust.Shared.Physics.BodyType.Static));
        });

        await server.WaitPost(() => transforms.SetCoordinates(item, otherMap.GridCoords));
        await pair.RunSeconds(0.15f);
        await server.WaitAssertion(() =>
        {
            Assert.That(em.HasComponent<TimeDilatedPhysicsComponent>(item), Is.False);
            var body = em.GetComponent<PhysicsComponent>(item);
            Assert.That(body.BodyType, Is.Not.EqualTo(Robust.Shared.Physics.BodyType.Static));
            Assert.That(body.LinearVelocity.X, Is.GreaterThan(0f));
        });

        await pair.CleanReturnAsync();
    }
}
