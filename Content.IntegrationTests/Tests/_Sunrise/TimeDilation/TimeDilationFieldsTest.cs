using System;
using System.Linq;
using System.Numerics;
using Content.Server.Singularity.Components;
using Content.Shared._Sunrise.TimeDilation;
using Content.Shared.Anomaly.Components;
using Content.Shared.Body;
using Content.Shared.Metabolism;
using Content.Shared.Mindshield.Components;
using Content.Shared.Movement.Components;
using Content.Shared.NPC.Prototypes;
using Content.Shared.NPC.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Prototypes;
using Robust.Shared.Spawners;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests._Sunrise.TimeDilation;

[TestFixture]
public sealed class TimeDilationFieldsTest
{
    private static readonly ProtoId<NpcFactionPrototype> ImmuneFaction = "SimpleHostile";

    [TestPrototypes]
    private const string Prototypes = """
        - type: entity
          id: SunriseTestTimeDilationField
          components:
          - type: Transform
          - type: TimedDespawn
            lifetime: 4
          - type: TimeDilationField
            radius: 3.5
            movementSpeedMultiplier: 0.15
            projectileSpeedMultiplier: 0.04
            processSpeedMultiplier: 0.15
            audioSpeedMultiplier: 0.2
            shader: unshaded
            growDuration: 0.2
            shrinkDuration: 0.5
        """;

    [Test]
    public async Task FieldSlowsAnomalyGravityAndMetabolism()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid field = default, anomaly = default, organ = default;
        TimeSpan pulse = default, gravity = default, metabolism = default;

        await server.WaitPost(() =>
        {
            anomaly = entities.SpawnEntity("AnomalyGravity", map.GridCoords);
            var human = entities.SpawnEntity("MobHuman", map.GridCoords.Offset(Vector2.UnitX));
            organ = entities.GetComponent<BodyComponent>(human).Organs!.ContainedEntities
                .First(entities.HasComponent<MetabolizerComponent>);
            pulse = entities.GetComponent<AnomalyComponent>(anomaly).NextPulseTime;
            gravity = entities.GetComponent<GravityWellComponent>(anomaly).NextPulseTime;
            metabolism = entities.GetComponent<MetabolizerComponent>(organ).NextUpdate;
            field = entities.SpawnEntity("SunriseTestTimeDilationField", map.GridCoords);
        });

        await pair.RunSeconds(0.65f);
        await server.WaitAssertion(() =>
        {
            var anomalyDelay = entities.GetComponent<AnomalyComponent>(anomaly).NextPulseTime - pulse;
            var gravityDelay = entities.GetComponent<GravityWellComponent>(anomaly).NextPulseTime - gravity;
            Assert.Multiple(() =>
            {
                Assert.That(anomalyDelay, Is.GreaterThan(TimeSpan.FromSeconds(0.4)), "Автономный пульс аномалии");
                Assert.That(gravityDelay.TotalSeconds, Is.EqualTo(anomalyDelay.TotalSeconds).Within(0.001));
                Assert.That(entities.GetComponent<MetabolizerComponent>(organ).NextUpdate - metabolism,
                    Is.InRange(TimeSpan.FromSeconds(0.3), TimeSpan.FromSeconds(0.6)));
            });
        });

        await server.WaitPost(() =>
        {
            pulse = entities.GetComponent<AnomalyComponent>(anomaly).NextPulseTime;
            entities.DeleteEntity(field);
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
        var initialRadius = 0f;

        await server.WaitPost(() =>
        {
            field = entities.SpawnEntity(null, map.GridCoords);
            var component = entities.AddComponent<TimeDilationFieldComponent>(field);
            component.MovementSpeedMultiplier = 0.4f;
            near = entities.SpawnEntity("MobHuman", map.GridCoords.Offset(Vector2.UnitX * 0.7f));
            far = entities.SpawnEntity("MobHuman", map.GridCoords.Offset(Vector2.UnitX * 2.4f));

            dilation.SetFieldRadius(field, 3f, TimeSpan.FromSeconds(0.6));
            initialRadius = dilation.GetFieldRadius((field, component), dilation.GetFieldTime(field));
        });
        await server.WaitAssertion(() => Assert.That(initialRadius, Is.Zero));

        await pair.RunSeconds(0.28f);
        await server.WaitAssertion(() =>
        {
            Assert.That(entities.HasComponent<TimeDilationComponent>(near), Is.True);
            Assert.That(entities.HasComponent<TimeDilationComponent>(far), Is.False);
        });

        await pair.RunSeconds(0.4f);
        await server.WaitAssertion(() => Assert.That(entities.HasComponent<TimeDilationComponent>(far), Is.True));

        await server.WaitPost(() => dilation.SetFieldRadius(field, 0f, TimeSpan.FromSeconds(0.6)));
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
        float fullRadius = 0f, shrunkRadius = 0f, restoredRadius = 0f, detachedRadius = 0f;

        await server.WaitPost(() =>
        {
            var uid = entities.SpawnEntity(null, map.GridCoords);
            var field = entities.AddComponent<TimeDilationFieldComponent>(uid);
            dilation.SetFieldRadius((uid, field), 4f);
            field.ShrinkDuration = TimeSpan.FromSeconds(2);
            fullRadius = dilation.GetFieldRadius((uid, field));

            var despawn = entities.AddComponent<TimedDespawnComponent>(uid);
            despawn.Lifetime = 1f;
            shrunkRadius = dilation.GetFieldRadius((uid, field));

            despawn.Lifetime = 4f;
            restoredRadius = dilation.GetFieldRadius((uid, field));
            entities.RemoveComponent<TimedDespawnComponent>(uid);
            detachedRadius = dilation.GetFieldRadius((uid, field));
        });

        await server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(fullRadius, Is.EqualTo(4f));
                Assert.That(shrunkRadius, Is.EqualTo(2f).Within(0.01));
                Assert.That(restoredRadius, Is.EqualTo(4f));
                Assert.That(detachedRadius, Is.EqualTo(4f));
            });
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task FieldReplicatesRadiusTimelineAndShaderChanges()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var (server, client) = pair;
        var map = await pair.CreateTestMap();
        var serverDilation = server.System<SharedTimeDilationSystem>();
        var clientDilation = client.System<SharedTimeDilationSystem>();
        EntityUid fieldUid = default;
        NetEntity netField = default;
        TimeSpan start = default, resizedAt = default, growDuration = default, shrinkDuration = default;
        float initialRadius = 0f;

        await server.WaitPost(() =>
        {
            fieldUid = server.EntMan.SpawnEntity("SunriseTestTimeDilationField", map.GridCoords);
            netField = server.EntMan.GetNetEntity(fieldUid);
            start = serverDilation.GetFieldTime(fieldUid);
            var field = server.EntMan.GetComponent<TimeDilationFieldComponent>(fieldUid);
            initialRadius = field.Radius;
            growDuration = field.GrowDuration;
            shrinkDuration = field.ShrinkDuration;
        });

        await pair.RunTicksSync(5);
        await client.WaitAssertion(() =>
        {
            var uid = client.EntMan.GetEntity(netField);
            var field = client.EntMan.GetComponent<TimeDilationFieldComponent>(uid);
            Assert.That(field.Shader, Is.EqualTo("unshaded"));
            Assert.That(clientDilation.GetFieldRadius((uid, field), start), Is.Zero);
            Assert.That(clientDilation.GetFieldRadius((uid, field), start + growDuration / 2),
                Is.EqualTo(initialRadius / 2).Within(0.01f));
            Assert.That(field.EndTime, Is.Not.Null);
            var end = field.EndTime!.Value;
            Assert.That(clientDilation.GetFieldRadius((uid, field), end - shrinkDuration / 2),
                Is.EqualTo(initialRadius / 2).Within(0.01f));
            Assert.That(clientDilation.GetFieldRadius((uid, field), end), Is.Zero);
        });

        await pair.RunSeconds(0.45f);
        await server.WaitPost(() =>
        {
            resizedAt = serverDilation.GetFieldTime(fieldUid);
            serverDilation.SetFieldRadius(fieldUid, 4f, TimeSpan.FromSeconds(0.4));
            serverDilation.SetFieldShader(fieldUid, "SunriseTemporalAnomalyAftermath");
            server.EntMan.GetComponent<TimedDespawnComponent>(fieldUid).Lifetime = 2f;
        });

        await pair.RunTicksSync(5);
        await client.WaitAssertion(() =>
        {
            var uid = client.EntMan.GetEntity(netField);
            var field = client.EntMan.GetComponent<TimeDilationFieldComponent>(uid);
            Assert.That(field.Shader, Is.EqualTo("SunriseTemporalAnomalyAftermath"));
            Assert.That(clientDilation.GetFieldRadius((uid, field), resizedAt + TimeSpan.FromSeconds(0.2)),
                Is.EqualTo((initialRadius + 4f) / 2).Within(0.01f));
            Assert.That(field.EndTime, Is.Not.Null);
            var end = field.EndTime!.Value;
            Assert.That((end - resizedAt).TotalSeconds, Is.EqualTo(2).Within(0.05));
            Assert.That(clientDilation.GetFieldRadius((uid, field), end - shrinkDuration / 2),
                Is.EqualTo(2f).Within(0.01f));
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

        await server.WaitPost(() =>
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
            Assert.Multiple(() =>
            {
                Assert.That(em.GetComponent<TimeDilationComponent>(target).Movement, Is.EqualTo(0.2f));
                Assert.That(em.GetComponent<TimeDilationComponent>(shielded).Movement, Is.EqualTo(0.6f));
                Assert.That(em.GetComponent<TimeDilationComponent>(allied).Movement, Is.EqualTo(0.6f));
                Assert.That(em.GetComponent<TimeDilationComponent>(projectile).ProjectileSpeed, Is.EqualTo(0.5f));
            });
        });

        await server.WaitPost(() => em.RemoveComponent<TimeDilationFieldComponent>(wideField));
        await server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(em.HasComponent<TimeDilationComponent>(shielded), Is.False);
                Assert.That(em.HasComponent<TimeDilationComponent>(allied), Is.False);
                Assert.That(em.HasComponent<TimeDilationComponent>(projectile), Is.False);
                Assert.That(em.GetComponent<TimeDilationComponent>(target).Movement, Is.EqualTo(0.2f));
            });
        });

        await server.WaitPost(() => transform.SetCoordinates(target, map.GridCoords.Offset(new Vector2(6f, 0f))));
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

        await server.WaitPost(() =>
        {
            target = em.SpawnEntity("Crowbar", map.GridCoords);
            strong = em.SpawnEntity(null, map.GridCoords);
            weak = em.SpawnEntity(null, map.GridCoords);
            body = em.GetComponent<PhysicsComponent>(target);
            physics.SetLinearVelocity(target, new Vector2(4f, 0f), body: body);

            dilation.Apply(target, strong, time.CurTime + TimeSpan.FromSeconds(0.15), new(0f, 0f, 0f));
            dilation.Apply(target, weak, time.CurTime + TimeSpan.FromSeconds(3), new(0.6f, 0.4f, 0.5f));
        });

        await server.WaitAssertion(() =>
        {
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
        });

        await server.WaitPost(() =>
        {
            physics.SetLinearVelocity(target, new Vector2(-1f, 0.5f), body: body);
            physics.SetAngularVelocity(target, -2f, body: body);
            dilation.Apply(target, strong, time.CurTime + TimeSpan.FromSeconds(1), new(1f, 1f, 0f));
        });
        await server.WaitAssertion(() => Assert.That(body.BodyType, Is.EqualTo(BodyType.Static)));

        await server.WaitPost(() => dilation.RemoveSource(target, strong));
        await server.WaitAssertion(() =>
        {
            Assert.That(body.LinearVelocity, Is.EqualTo(new Vector2(-1f, 0.5f)));
            Assert.That(body.AngularVelocity, Is.EqualTo(-2f));
        });

        await server.WaitPost(() => dilation.RemoveSource(target, weak));
        await server.WaitAssertion(() =>
        {
            Assert.That(em.HasComponent<TimeDilationComponent>(target), Is.False);
            Assert.That(em.HasComponent<TimeDilatedPhysicsComponent>(target), Is.False);
            Assert.That(body.LinearVelocity, Is.EqualTo(new Vector2(-2f, 1f)));
            Assert.That(body.AngularVelocity, Is.EqualTo(-4f));
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// Проверяет, что управляемое поле не передаёт клиенту короткий ExpiresAt (чтобы скорость не сбрасывалась
    /// в окне клиентского предикта) и корректно снимает замедление после удаления поля.
    /// </summary>
    [Test]
    public async Task FieldKeepsClientMovementSlowedWithoutExpiringInPrediction()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var (server, client) = pair;
        var map = await pair.CreateTestMap();
        EntityUid human = default, field = default;
        NetEntity netHuman = default;
        GameTick initialModifiedTick = default;

        await server.WaitPost(() =>
        {
            human = server.EntMan.SpawnEntity("MobHuman", map.GridCoords);
            netHuman = server.EntMan.GetNetEntity(human);
            field = server.EntMan.SpawnEntity("SunriseTestTimeDilationField", map.GridCoords);
        });

        await pair.RunSeconds(0.5f);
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

        await pair.RunSeconds(0.4f);
        await server.WaitAssertion(() =>
            Assert.That(server.EntMan.GetComponent<TimeDilationComponent>(human).LastModifiedTick,
                Is.EqualTo(initialModifiedTick)));

        await client.WaitAssertion(() =>
        {
            var uid = client.EntMan.GetEntity(netHuman);
            var dilation = client.EntMan.GetComponent<TimeDilationComponent>(uid);
            var speed = client.EntMan.GetComponent<MovementSpeedModifierComponent>(uid);
            Assert.That(dilation.ExpiresAt, Is.Null);
            Assert.That(speed.WalkSpeedModifier, Is.LessThan(0.5f));
            Assert.That(speed.SprintSpeedModifier, Is.LessThan(0.5f));
        });

        await server.WaitPost(() => server.EntMan.DeleteEntity(field));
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
}
