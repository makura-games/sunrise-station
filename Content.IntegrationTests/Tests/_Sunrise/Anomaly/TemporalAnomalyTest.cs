using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Server._Sunrise.Anomaly;
using Content.Server.Anomaly;
using Content.Server.Anomaly.Components;
using Content.Server.Atmos.Components;
using Content.Server.Gravity;
using Content.Shared._Sunrise.Throwing;
using Content.Shared._Sunrise.TimeDilation;
using Content.Shared.Anomaly.Components;
using Content.Shared.Damage.Components;
using Content.Shared.Interaction;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Systems;
using Content.Shared.Throwing;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Sunrise.Anomaly;

[TestFixture]
public sealed class TemporalAnomalyTest
{
    private const string Anomaly = "SunriseAnomalyTemporal";
    private const string Passive = "SunriseTemporalAnomalyField";
    private const string Aftermath = "SunriseTemporalAnomalyAftermath";

    [Test]
    public async Task PassiveFieldSlowsGroundedAndWeightlessMovementOnBothSides()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var (server, client) = pair;
        var entities = server.EntMan;
        var map = await pair.CreateTestMap();
        var transform = server.System<SharedTransformSystem>();
        var physics = server.System<SharedPhysicsSystem>();
        var gravity = server.System<GravitySystem>();
        var mover = server.System<SharedMoverController>();
        var originalBody = pair.Player!.AttachedEntity;
        var outside = map.GridCoords.Offset(new Vector2(6.5f, 0.5f));
        var inside = map.GridCoords.Offset(new Vector2(2.5f, 0.5f));
        EntityUid player = default;
        NetEntity netPlayer = default;
        float grounded = 0f, weightless = 0f, runningSpeed = 0f;

        try
        {
            await server.WaitAssertion(() =>
            {
                var maps = server.System<SharedMapSystem>();
                for (var x = 0; x <= 6; x++)
                {
                    for (var y = 0; y <= 3; y++)
                        maps.SetTile(map.Grid, map.Grid, new Vector2i(x, y), map.Tile.Tile);
                }

                gravity.EnableGravity(map.Grid);
                entities.SpawnEntity(Anomaly, map.GridCoords);
                player = entities.SpawnEntity("MobHuman", outside);
                entities.RemoveComponent<BarotraumaComponent>(player);
                netPlayer = entities.GetNetEntity(player);
                server.PlayerMan.SetAttachedEntity(pair.Player, player);
                mover.SetVelocityDirection((player, entities.GetComponent<InputMoverComponent>(player)), Direction.North, 0, true);
            });
            await pair.RunTicksSync(12);
            await server.WaitAssertion(() =>
            {
                var movement = entities.GetComponent<MovementSpeedModifierComponent>(player);
                grounded = movement.CurrentSprintSpeed;
                weightless = movement.WeightlessSprintSpeed;
                Assert.That(grounded, Is.Positive);
                Assert.That(weightless, Is.Positive);
                Assert.That(gravity.IsWeightless(player), Is.False);
                runningSpeed = entities.GetComponent<PhysicsComponent>(player).LinearVelocity.Length();
                Assert.That(runningSpeed, Is.EqualTo(grounded).Within(0.01f));
                MoveTo(inside);
            });

            await pair.RunTicksSync(12);
            await server.WaitAssertion(() => CheckServerMovement(0.8f));
            await client.WaitAssertion(() => CheckMovement(client.EntMan, client.EntMan.GetEntity(netPlayer), 0.8f));

            await server.WaitPost(() => MoveTo(outside));
            await pair.RunTicksSync(12);
            await server.WaitAssertion(() => CheckServerMovement(1f));
            await client.WaitAssertion(() => CheckMovement(client.EntMan, client.EntMan.GetEntity(netPlayer), 1f));
        }
        finally
        {
            await server.WaitPost(() => server.PlayerMan.SetAttachedEntity(pair.Player,
                originalBody is { } uid && entities.EntityExists(uid) ? uid : null));
        }

        await pair.CleanReturnAsync();

        void MoveTo(EntityCoordinates coordinates)
        {
            transform.SetCoordinates(player, coordinates);
            physics.SetLinearVelocity(player, Vector2.Zero);
        }

        void CheckServerMovement(float scale)
        {
            Assert.That(gravity.IsWeightless(player), Is.False);
            Assert.That(entities.GetComponent<PhysicsComponent>(player).LinearVelocity.Length(),
                Is.EqualTo(runningSpeed * scale).Within(0.01f), "Sprint velocity on the station floor");
            CheckMovement(entities, player, scale);
        }

        void CheckMovement(IEntityManager entityManager, EntityUid uid, float scale)
        {
            var movement = entityManager.GetComponent<MovementSpeedModifierComponent>(uid);
            Assert.Multiple(() =>
            {
                Assert.That(movement.CurrentSprintSpeed, Is.EqualTo(grounded * scale).Within(0.001f), "Grounded speed");
                Assert.That(movement.WeightlessSprintSpeed, Is.EqualTo(weightless * scale).Within(0.001f), "Weightless speed");
            });
        }
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task ThrowSlowsWhenCrossingPassiveField(bool compensateFriction)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var map = await pair.CreateTestMap();
        var transform = server.System<SharedTransformSystem>();
        var dilation = server.System<SharedTimeDilationSystem>();
        var center = map.GridCoords.Offset(new Vector2(0.5f, 0.5f));
        EntityUid item = default;
        var inside = false;

        await server.WaitAssertion(() =>
        {
            var maps = server.System<SharedMapSystem>();
            for (var x = -14; x <= 9; x++)
                maps.SetTile(map.Grid, map.Grid, new Vector2i(x, 0), map.Tile.Tile);

            server.System<GravitySystem>().EnableGravity(map.Grid);
            entities.SpawnEntity(Anomaly, center);
            item = entities.SpawnEntity("Crowbar", center.Offset(8.5f * Vector2.UnitX));
            var distance = compensateFriction ? 4.1f : 15f;
            Assert.That(server.System<ThrowingSystem>().TryThrow(item, -distance * Vector2.UnitX,
                compensateFriction: compensateFriction, doSpin: false), Is.True);
        });

        for (var i = 0; i < 80 && !inside; i++)
        {
            await pair.RunTicksSync(1);
            await server.WaitAssertion(() =>
            {
                var x = transform.GetMapCoordinates(item).Position.X - transform.ToMapCoordinates(center).Position.X;
                if (x > 4.85f)
                    return;

                inside = true;
                Assert.That(entities.HasComponent<ThrownItemComponent>(item), Is.EqualTo(!compensateFriction));
                Assert.That(dilation.GetTimerSpeed(item), Is.EqualTo(0.75f));
                Assert.That(entities.HasComponent<TimeDilatedPhysicsComponent>(item), Is.True);
            });
        }

        Assert.That(inside, Is.True, "The item must cross the field boundary with the ordinary throw physics.");
        await pair.RunSeconds(2f);
        await server.WaitAssertion(() =>
        {
            Assert.That(dilation.GetTimerSpeed(item), Is.EqualTo(1f));
            Assert.That(entities.HasComponent<TimeDilatedPhysicsComponent>(item), Is.False);

            if (!compensateFriction)
            {
                var body = entities.GetComponent<PhysicsComponent>(item);
                server.System<SharedPhysicsSystem>().SetAwake((item, body), false);
            }

            Assert.That(entities.HasComponent<SlidingThrownItemComponent>(item), Is.False);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ScannerCanLinkTemporalAnomalyToVessel()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var scanners = server.System<AnomalyScannerSystem>();
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var anomaly = entities.SpawnEntity(Anomaly, map.GridCoords);
            var adjacent = map.GridCoords.Offset(Vector2.UnitX);
            var user = entities.SpawnEntity("MobHuman", adjacent);
            var scanner = entities.SpawnEntity("AnomalyScanner", adjacent);
            var vessel = entities.SpawnEntity("MachineAnomalyVessel", adjacent);
            var connection = entities.GetComponent<AnomalyVesselComponent>(vessel);

            scanners.UpdateScannerWithNewAnomaly(scanner, anomaly);
            Assert.That(entities.GetComponent<AnomalyScannerComponent>(scanner).ScannedAnomaly, Is.EqualTo(anomaly));
            entities.EventBus.RaiseLocalEvent(vessel, new InteractUsingEvent(user, scanner, vessel, adjacent), true);
            Assert.That(connection.Anomaly, Is.EqualTo(anomaly));
            Assert.That(entities.GetComponent<AnomalyComponent>(anomaly).ConnectedVessel, Is.EqualTo(vessel));

            entities.DeleteEntity(anomaly);
            Assert.That(connection.Anomaly, Is.Null);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task PassiveFieldSlowsApeParticles()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var dilation = server.System<SharedTimeDilationSystem>();
        var map = await pair.CreateTestMap();
        var pausedMap = await pair.CreateTestMap();
        EntityUid anomaly = default, particle = default;

        await server.WaitAssertion(() =>
        {
            Assert.That(server.ResolveDependency<IPrototypeManager>().HasIndex<EntityPrototype>(Anomaly), Is.True);
            anomaly = entities.SpawnEntity(Anomaly, map.GridCoords);
            particle = entities.SpawnEntity("AnomalousParticleDelta", map.GridCoords.Offset(Vector2.UnitX * 2f));
            server.System<SharedPhysicsSystem>().SetLinearVelocity(particle, Vector2.UnitX * 4f);
        });

        await pair.RunSeconds(0.15f);
        await server.WaitAssertion(() =>
        {
            var field = FindFields(entities, Passive).Single();
            Assert.That(dilation.GetFieldRadius(field), Is.EqualTo(5f));
            Assert.That(dilation.GetTimerSpeed(particle), Is.EqualTo(0.75f));
            Assert.That(entities.GetComponent<PhysicsComponent>(particle).LinearVelocity.X, Is.LessThan(4f));
            Assert.That(dilation.GetTimerSpeed(anomaly), Is.EqualTo(1f));
            Assert.That(entities.GetComponent<TransformComponent>(field).ParentUid, Is.Not.EqualTo(anomaly));
            server.System<SharedMapSystem>().SetPaused(pausedMap.MapId, true);
            server.System<SharedTransformSystem>().SetCoordinates(anomaly, pausedMap.GridCoords);
        });
        await pair.RunSeconds(0.15f);
        await server.WaitAssertion(() =>
        {
            var field = FindFields(entities, Passive).Single();
            Assert.That(entities.GetComponent<TransformComponent>(field).MapID, Is.EqualTo(pausedMap.MapId));
            Assert.That(entities.GetComponent<MetaDataComponent>(field).EntityPaused, Is.True);
            Assert.That(dilation.GetTimerSpeed(particle), Is.EqualTo(1f));
            entities.DeleteEntity(anomaly);
        });
        await pair.RunSeconds(0.15f);
        await server.WaitAssertion(() =>
        {
            Assert.That(FindFields(entities, Passive), Is.Empty);
            Assert.That(FindFields(entities, Aftermath), Is.Empty);
            Assert.That(dilation.GetTimerSpeed(particle), Is.EqualTo(1f));
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task PulseExpandsSameFieldAndRestoresPassiveRadius()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var dilation = server.System<SharedTimeDilationSystem>();
        var audio = server.System<SharedAudioSystem>();
        var transform = server.System<SharedTransformSystem>();
        var map = await pair.CreateTestMap();
        TemporalAnomalyComponent tuning = default!;
        EntityUid anomaly = default, source = default, stream = default;
        Entity<TimeDilationFieldComponent> field = default;

        await server.WaitAssertion(() =>
        {
            anomaly = entities.SpawnEntity(Anomaly, map.GridCoords);
            tuning = entities.GetComponent<TemporalAnomalyComponent>(anomaly);
            field = FindFields(entities, Passive).Single();
            source = entities.SpawnEntity(null, map.GridCoords.Offset(Vector2.UnitX * 2f));
            stream = audio.PlayPvs(new SoundPathSpecifier("/Audio/Effects/double_beep.ogg"), source,
                AudioParams.Default.WithLoop(true))!.Value.Entity;
        });
        await pair.RunSeconds(0.1f);
        await server.WaitAssertion(() =>
        {
            CheckAudioSpeed(0.8f);
            RaisePulse(entities, anomaly, 1f, 1f);
            Assert.That(dilation.GetFieldRadius(field), Is.EqualTo(5f));
        });
        var maps = server.System<SharedMapSystem>();
        var pausedRadius = 0f;
        await pair.RunSeconds(0.2f);
        await server.WaitAssertion(() =>
        {
            pausedRadius = dilation.GetFieldRadius(field);
            Assert.That(pausedRadius, Is.InRange(5.1f, 14.9f));
            maps.SetPaused(map.MapId, true);
        });
        await pair.RunSeconds(0.8f);
        await server.WaitAssertion(() =>
        {
            Assert.That(dilation.GetFieldRadius(field), Is.EqualTo(pausedRadius));
            maps.SetPaused(map.MapId, false);
        });
        await pair.RunSeconds((float) tuning.PulseGrowDuration.TotalSeconds - 0.15f);
        await server.WaitAssertion(() =>
        {
            Assert.That(dilation.GetFieldRadius(field), Is.EqualTo(15f));
            Assert.That(field.Comp.ProjectileSpeedMultiplier, Is.EqualTo(tuning.PulseProjectileSpeed.Y));
            CheckAudioSpeed(tuning.PulseMoveSpeed.Y);
            RaisePulse(entities, anomaly, 0f, 0f);
            Assert.That(FindFields(entities, Passive).Single().Owner, Is.EqualTo(field.Owner));
            Assert.That(dilation.GetFieldRadius(field), Is.EqualTo(15f));
        });
        await pair.RunSeconds(tuning.PulseSeconds.X - 0.4f);
        await server.WaitAssertion(() =>
        {
            Assert.That(dilation.GetFieldRadius(field), Is.InRange(5.1f, 9.9f));
            Assert.That(field.Comp.ProjectileSpeedMultiplier, Is.EqualTo(tuning.PulseProjectileSpeed.X));
            CheckAudioSpeed(tuning.PulseMoveSpeed.X);
        });
        await pair.RunSeconds(0.6f);
        await server.WaitAssertion(() =>
        {
            Assert.That(dilation.GetFieldRadius(field), Is.EqualTo(5f));
            Assert.That(field.Comp.ProjectileSpeedMultiplier, Is.EqualTo(0.75f));
            CheckAudioSpeed(0.8f);
            transform.SetCoordinates(source, map.GridCoords.Offset(Vector2.UnitX * 6f));
        });
        await pair.RunSeconds(0.1f);
        await server.WaitAssertion(() => CheckAudioSpeed(1f));
        await pair.CleanReturnAsync();

        void CheckAudioSpeed(float speed) =>
            Assert.That(entities.GetComponent<TimeDilatedAudioComponent>(stream).Speed, Is.EqualTo(speed));
    }

    [TestCase(20f, 0.45f)]
    [TestCase(40f, 0.30f)]
    public async Task CollapseFrontOutrunsCapturedRunners(float radius, float movementMultiplier)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var map = await pair.CreateTestMap();
        var maps = server.System<SharedMapSystem>();
        var movers = server.System<SharedMoverController>();
        var dilation = server.System<SharedTimeDilationSystem>();
        var transform = server.System<SharedTransformSystem>();
        var center = map.GridCoords.Offset(new Vector2(0.5f, 0.5f));
        Entity<TimeDilationFieldComponent> field = default;
        EntityUid captured = default, escaping = default;
        var baselineSprint = 0f;

        await server.WaitAssertion(() =>
        {
            for (var x = 0; x <= 10; x++)
            {
                maps.SetTile(map.Grid, map.Grid, new Vector2i(x, 0), map.Tile.Tile);
                maps.SetTile(map.Grid, map.Grid, new Vector2i(x, 1), map.Tile.Tile);
            }

            server.System<GravitySystem>().EnableGravity(map.Grid);
            captured = SpawnRunner(new Vector2(0.15f, 0f));
            escaping = SpawnRunner(new Vector2(2f, 1f));
        });
        await pair.RunTicksSync(3);
        await server.WaitAssertion(() =>
        {
            baselineSprint = entities.GetComponent<MovementSpeedModifierComponent>(captured).CurrentSprintSpeed;
            var uid = entities.SpawnEntity(Aftermath, center);
            field = (uid, entities.GetComponent<TimeDilationFieldComponent>(uid));
            field.Comp.MovementSpeedMultiplier = movementMultiplier;
            dilation.SetFieldRadius(field.AsNullable(), radius);
        });

        await pair.RunSeconds(0.35f);
        await server.WaitAssertion(() =>
        {
            Assert.That(entities.GetComponent<MovementSpeedModifierComponent>(captured).CurrentSprintSpeed,
                Is.EqualTo(baselineSprint * movementMultiplier).Within(0.001f));
            SetRunning(captured, true);
            SetRunning(escaping, true);
        });

        await pair.RunSeconds(0.8f);
        await server.WaitAssertion(() =>
        {
            var elapsed = (float) (dilation.GetFieldTime(field) - field.Comp.StartTime).TotalSeconds;
            var front = dilation.GetFieldRadius(field);
            Assert.That(front, Is.EqualTo(elapsed * 3.5f).Within(0.001f));
            Assert.That(DistanceFromCenter(captured), Is.LessThan(front));
            Assert.That(DistanceFromCenter(escaping), Is.GreaterThan(front));
            var capturedSpeed = entities.GetComponent<PhysicsComponent>(captured).LinearVelocity.Length();
            Assert.That(capturedSpeed, Is.EqualTo(baselineSprint * movementMultiplier).Within(0.01f));
            Assert.That(capturedSpeed, Is.LessThan(3.5f));
            Assert.That(entities.GetComponent<PhysicsComponent>(escaping).LinearVelocity.Length(), Is.GreaterThan(3.5f));
            SetRunning(captured, false);
            SetRunning(escaping, false);
        });

        await pair.RunSeconds(radius / 3.5f);
        await server.WaitAssertion(() =>
        {
            Assert.That(dilation.GetFieldRadius(field), Is.EqualTo(radius));
            Assert.That(DistanceFromCenter(captured), Is.LessThan(radius));
            Assert.That(entities.GetComponent<MovementSpeedModifierComponent>(captured).CurrentSprintSpeed,
                Is.EqualTo(baselineSprint * movementMultiplier).Within(0.001f));
        });
        await pair.CleanReturnAsync();

        EntityUid SpawnRunner(Vector2 offset)
        {
            var uid = entities.SpawnEntity("MobHuman", center.Offset(offset));
            entities.RemoveComponent<BarotraumaComponent>(uid);
            return uid;
        }

        void SetRunning(EntityUid uid, bool enabled) =>
            movers.SetVelocityDirection((uid, entities.GetComponent<InputMoverComponent>(uid)), Direction.East, 0, enabled);

        float DistanceFromCenter(EntityUid uid) => Vector2.Distance(
            transform.GetWorldPosition(uid), transform.ToMapCoordinates(center).Position);
    }

    [Test]
    public async Task AftermathOutlivesAnomaly()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var anomalySystem = server.System<AnomalySystem>();
        var dilation = server.System<SharedTimeDilationSystem>();
        var map = await pair.CreateTestMap();
        EntityUid anomaly = default, inside = default, outside = default;
        Entity<TimeDilationFieldComponent> passive = default, aftermath = default;
        var ramp = 0f;
        var life = 0f;

        await server.WaitAssertion(() =>
        {
            anomaly = entities.SpawnEntity(Anomaly, map.GridCoords);
            passive = FindFields(entities, Passive).Single();
            Assert.That(entities.GetComponent<DamageOnInteractComponent>(anomaly).IsDamageActive, Is.False);
            Assert.That(entities.GetComponent<DamageOnAttackedComponent>(anomaly).IsDamageActive, Is.False);
            anomalySystem.StartSupercriticalEvent(anomaly);
            var endTime = entities.GetComponent<AnomalySupercriticalComponent>(anomaly).EndTime;
            Assert.That(dilation.GetFieldRadius(passive, endTime), Is.Zero);
            Assert.That(dilation.GetFieldRadius(passive, endTime - TimeSpan.FromSeconds(1)), Is.Positive);
            RaisePulse(entities, anomaly, 1f, 1f);
            Assert.That(passive.Comp.Radius, Is.Zero);
        });
        await pair.RunSeconds(2f);
        await server.WaitAssertion(() =>
        {
            Assert.That(dilation.GetFieldRadius(passive), Is.InRange(0.01f, 4.99f));
            Assert.That(FindFields(entities, Aftermath), Is.Empty);
            var configuredRadius = entities.GetComponent<TemporalAnomalyComponent>(anomaly).AftermathRadius;
            anomalySystem.DoAnomalySupercriticalEvent(anomaly);
            aftermath = FindFields(entities, Aftermath).Single();
            Assert.That(dilation.GetFieldRadius(aftermath), Is.Zero);
            ramp = aftermath.Comp.Radius / aftermath.Comp.ExpansionSpeed;
            life = (float) (aftermath.Comp.EndTime!.Value - aftermath.Comp.StartTime).TotalSeconds;
            Assert.That(life, Is.InRange(60f, 180f));
            Assert.That(aftermath.Comp.ExpansionSpeed, Is.EqualTo(3.5f));
            Assert.That(aftermath.Comp.Radius, Is.InRange(configuredRadius.X, configuredRadius.Y));
            Assert.That(aftermath.Comp.AudioSpeedMultiplier, Is.EqualTo(aftermath.Comp.MovementSpeedMultiplier).And.InRange(0.30f, 0.45f));
        });
        await pair.RunSeconds(0.4f);
        await server.WaitAssertion(() =>
        {
            var elapsed = (float) (dilation.GetFieldTime(aftermath) - aftermath.Comp.StartTime).TotalSeconds;
            Assert.That(elapsed, Is.InRange(0.4f, 0.5f));
            Assert.That(dilation.GetFieldRadius(aftermath), Is.EqualTo(elapsed / ramp * aftermath.Comp.Radius).Within(0.001f));
        });
        await pair.RunSeconds(ramp - 0.3f);
        await server.WaitAssertion(() =>
        {
            Assert.That(entities.EntityExists(anomaly), Is.False);
            Assert.That(FindFields(entities, Passive), Is.Empty);
            Assert.That(dilation.GetFieldRadius(aftermath), Is.EqualTo(aftermath.Comp.Radius));
            var center = entities.GetComponent<TransformComponent>(aftermath).Coordinates;
            inside = entities.SpawnAttachedTo("AnomalousParticleDelta", center.Offset(Vector2.UnitX * (aftermath.Comp.Radius - 1f)));
            outside = entities.SpawnAttachedTo("AnomalousParticleDelta", center.Offset(Vector2.UnitX * (aftermath.Comp.Radius + 1f)));
        });
        await pair.RunSeconds(0.15f);
        await server.WaitAssertion(() =>
        {
            Assert.That(dilation.GetTimerSpeed(inside), Is.EqualTo(aftermath.Comp.ProjectileSpeedMultiplier));
            Assert.That(dilation.GetTimerSpeed(outside), Is.EqualTo(1f));
        });
        await pair.RunSeconds(life - ramp - 4f);
        await server.WaitAssertion(() =>
        {
            Assert.That(dilation.GetFieldRadius(aftermath), Is.Positive.And.LessThan(aftermath.Comp.Radius));
        });
        await pair.RunSeconds(4.2f);
        await server.WaitAssertion(() => Assert.That(FindFields(entities, Aftermath), Is.Empty));
        await pair.CleanReturnAsync();
    }

    private static void RaisePulse(IEntityManager entities, EntityUid anomaly, float stability, float severity)
    {
        var ev = new AnomalyPulseEvent(anomaly, stability, severity, 1f);
        entities.EventBus.RaiseLocalEvent(anomaly, ref ev, true);
    }

    private static List<Entity<TimeDilationFieldComponent>> FindFields(IEntityManager entities, string prototype)
    {
        var fields = new List<Entity<TimeDilationFieldComponent>>();
        var query = entities.AllEntityQueryEnumerator<TimeDilationFieldComponent, MetaDataComponent>();
        while (query.MoveNext(out var uid, out var field, out var meta))
        {
            if (meta.EntityPrototype?.ID == prototype)
                fields.Add((uid, field));
        }

        return fields;
    }
}
