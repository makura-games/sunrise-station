using System;
using System.Numerics;
using Content.Server.Atmos.Components;
using Content.Shared._Sunrise.TimeDilation;
using Content.Shared.Anomaly.Components;
using Content.Shared.Body.Components;
using Content.Shared.Body.Systems;
using Content.Shared.Buckle;
using Content.Shared.Buckle.Components;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.FixedPoint;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Movement.Pulling.Systems;
using Content.Shared.Movement.Systems;
using Content.Shared.Nutrition.Components;
using Content.Shared.Nutrition.EntitySystems;
using Content.Shared.StatusEffectNew;
using Content.Shared.Temperature.Components;
using Content.Shared.Temperature.Systems;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Spawners;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests._Sunrise.Anomaly;

[TestFixture]
public sealed class TemporalAnomalyRecallTest
{
    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  id: SunriseTemporalRecallTest
  parent: SunriseAnomalyTemporal
  components:
  - type: TemporalAnomaly
    pulseSeconds: 3, 3
    pulseGrowDuration: 0.5
    pulseShrinkDuration: 1

- type: entity
  id: SunriseTemporalRecallFeedbackSlowFieldTest
  components:
  - type: TimeDilationField
    radius: 5
    projectileSpeedMultiplier: 0.05
";

    [Test]
    public async Task RecallFeedbackDoesNotLingerInStrongTimeDilation()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var map = await pair.CreateTestMap();
        var transform = server.System<SharedTransformSystem>();
        EntityUid target = default;
        var entry = map.GridCoords.Offset(new Vector2(2f, 0f));

        await server.WaitPost(() =>
        {
            entities.SpawnEntity("SunriseTemporalRecallFeedbackSlowFieldTest", map.GridCoords);
            target = entities.SpawnEntity("CrateGenericSteel", entry);
            var anomaly = entities.SpawnEntity("SunriseTemporalRecallTest", map.GridCoords);
            var pulse = new AnomalyPulseEvent(anomaly, 1f, 1f, 1f);
            entities.EventBus.RaiseLocalEvent(anomaly, ref pulse, true);
            transform.SetCoordinates(target, entry.Offset(Vector2.UnitX));
        });
        await pair.RunSeconds(3.1f);
        await server.WaitAssertion(() =>
            Assert.That(transform.GetWorldPosition(target), Is.EqualTo(transform.ToMapCoordinates(entry).Position)));
        await pair.RunSeconds(1f);
        await server.WaitAssertion(() =>
        {
            var effects = entities.EntityQueryEnumerator<TimedDespawnComponent, MetaDataComponent>();
            while (effects.MoveNext(out _, out _, out var metadata))
            {
                Assert.That(metadata.EntityPrototype?.ID,
                    Is.Not.EqualTo("EffectDesynchronizer"),
                    "Эффект десинхронизатора должен исчезать вовремя даже в поле с 5% скоростью таймеров.");
            }
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task CompletedPulseAllowsFreshSnapshotAndDoesNotRecaptureReturnedTargets()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var transform = server.System<SharedTransformSystem>();
        var map = await pair.CreateTestMap();
        EntityUid anomaly = default, target = default;
        await server.WaitPost(() =>
        {
            anomaly = entities.SpawnEntity("SunriseTemporalRecallTest", map.GridCoords);
            target = entities.SpawnEntity("CrateGenericSteel", map.GridCoords.Offset(new Vector2(10f, 0f)));
        });

        for (var cycle = 0; cycle < 2; cycle++)
        {
            var entry = map.GridCoords.Offset(new Vector2(10f + cycle, 0f));
            await server.WaitPost(() =>
            {
                transform.SetCoordinates(target, entry);
                var pulse = new AnomalyPulseEvent(anomaly, 1f, 1f, 1f);
                entities.EventBus.RaiseLocalEvent(anomaly, ref pulse, true);
            });
            await pair.RunSeconds(0.7f);
            await server.WaitPost(() => transform.SetCoordinates(target, map.GridCoords.Offset(new Vector2(20f, 0f))));
            await pair.RunSeconds(2f);
            await server.WaitAssertion(() =>
                Assert.That(transform.GetWorldPosition(target),
                    Is.EqualTo(transform.ToMapCoordinates(entry).Position)));
            var afterRecall = map.GridCoords.Offset(Vector2.UnitX);
            await server.WaitPost(() => transform.SetCoordinates(target, afterRecall));
            await pair.RunSeconds(0.4f);
            await server.WaitAssertion(() =>
                Assert.That(transform.GetWorldPosition(target),
                    Is.EqualTo(transform.ToMapCoordinates(afterRecall).Position)));
        }

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task PulseCapturesPassiveOccupantImmediatelyAndRestoresPhysiology()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var transform = server.System<SharedTransformSystem>();
        var blood = server.System<BloodstreamSystem>();
        var satiation = server.System<SatiationSystem>();
        var temperature = server.System<SharedTemperatureSystem>();
        var statuses = server.System<StatusEffectsSystem>();
        var map = await pair.CreateTestMap();
        var entry = map.GridCoords.Offset(new Vector2(2f, 0f));
        EntityUid target = default;
        float savedTemperature = 0f, savedHunger = 0f, savedThirst = 0f, savedBlood = 0f;
        bool stunAdded = false, speedAdded = false, frictionAdded = false;

        await server.WaitPost(() =>
        {
            target = entities.SpawnEntity("MobHuman", entry);
            entities.RemoveComponent<BarotraumaComponent>(target);
            var body = entities.GetComponent<BloodstreamComponent>(target);
            blood.TryRegulateBloodLevel((target, body), 1200, 0.8f);
            savedBlood = blood.GetBloodLevel((target, body));
            savedTemperature = entities.GetComponent<TemperatureComponent>(target).Temperature;
            var needs = entities.GetComponent<SatiationComponent>(target);
            savedHunger = satiation.GetValueOrNull((target, needs), SatiationSystem.Hunger)!.Value;
            savedThirst = satiation.GetValueOrNull((target, needs), SatiationSystem.Thirst)!.Value;
            stunAdded = statuses.TrySetStatusEffectDuration(target, "StatusEffectStunned", TimeSpan.FromSeconds(1.5));
            var movementStatuses = server.System<MovementModStatusSystem>();
            speedAdded = movementStatuses.TryAddMovementSpeedModDuration(
                target,
                "TaserSlowdownStatusEffect",
                TimeSpan.FromSeconds(1.5),
                0.3f,
                0.4f);
            frictionAdded = movementStatuses.TryAddFrictionModDuration(target, TimeSpan.FromSeconds(1.5), 0.6f, 0.7f);

            var anomaly = entities.SpawnEntity("SunriseTemporalRecallTest", map.GridCoords);
            var pulse = new AnomalyPulseEvent(anomaly, 1f, 1f, 1f);
            entities.EventBus.RaiseLocalEvent(anomaly, ref pulse, true);
            // Меняем всё до следующего тика: пассивная область должна сниматься прямо при начале пульса.
            transform.SetCoordinates(target, map.GridCoords.Offset(new Vector2(20f, 0f)));
            blood.TryRegulateBloodLevel((target, body), 1200, 0.4f);
            blood.TryModifyBleedAmount((target, body), 4f);
            satiation.SetValue((target, needs), SatiationSystem.Hunger, 20f);
            satiation.SetValue((target, needs), SatiationSystem.Thirst, 20f);
            var heat = entities.GetComponent<TemperatureComponent>(target);
            temperature.ChangeHeat((target, heat), (350f - heat.Temperature) * heat.HeatCapacity, true);
            statuses.TrySetStatusEffectDuration(target, "StatusEffectKnockdown", TimeSpan.FromSeconds(30));
            server.System<MobStateSystem>().ChangeMobState(target, MobState.Dead);
        });

        await server.WaitAssertion(() =>
        {
            Assert.That(stunAdded, Is.True);
            Assert.That(speedAdded, Is.True);
            Assert.That(frictionAdded, Is.True);
        });

        await pair.RunSeconds(2.7f);
        await server.WaitAssertion(() =>
            Assert.That(transform.GetWorldPosition(target),
                Is.Not.EqualTo(transform.ToMapCoordinates(entry).Position)));

        await pair.RunSeconds(0.35f);
        await server.WaitAssertion(() =>
        {
            Assert.That(transform.GetWorldPosition(target), Is.EqualTo(transform.ToMapCoordinates(entry).Position));
            Assert.That(entities.GetComponent<TemperatureComponent>(target).Temperature,
                Is.EqualTo(savedTemperature).Within(0.1f));
            var body = entities.GetComponent<BloodstreamComponent>(target);
            Assert.That(blood.GetBloodLevel((target, body)), Is.EqualTo(savedBlood).Within(0.005f));
            Assert.That(body.BleedAmount, Is.Zero);
            Assert.That(entities.GetComponent<MobStateComponent>(target).CurrentState, Is.EqualTo(MobState.Alive));
            var needs = entities.GetComponent<SatiationComponent>(target);
            Assert.That(satiation.GetValueOrNull((target, needs), SatiationSystem.Hunger),
                Is.EqualTo(savedHunger).Within(0.1f));
            Assert.That(satiation.GetValueOrNull((target, needs), SatiationSystem.Thirst),
                Is.EqualTo(savedThirst).Within(0.1f));
            Assert.That(statuses.HasStatusEffect(target, "StatusEffectKnockdown"), Is.False);
            Assert.That(statuses.TryGetStatusEffect(target, "TaserSlowdownStatusEffect", out var speedEffect), Is.True);
            var speedModifiers = entities.GetComponent<MovementModStatusEffectComponent>(speedEffect.Value);
            Assert.That(speedModifiers.WalkSpeedModifier, Is.EqualTo(0.3f));
            Assert.That(speedModifiers.SprintSpeedModifier, Is.EqualTo(0.4f));
            Assert.That(statuses.TryGetStatusEffect(target, "StatusEffectFriction", out var frictionEffect), Is.True);
            var frictionModifiers = entities.GetComponent<FrictionStatusEffectComponent>(frictionEffect.Value);
            Assert.That(frictionModifiers.FrictionModifier, Is.EqualTo(0.6f));
            Assert.That(frictionModifiers.AccelerationModifier, Is.EqualTo(0.7f));
            Assert.That(statuses.TryGetTime(target, "StatusEffectStunned", out var time), Is.True);
            Assert.That((time.EndEffectTime!.Value - server.ResolveDependency<IGameTiming>().CurTime).TotalSeconds,
                Is.InRange(1.3, 1.5));
        });
        await pair.CleanReturnAsync();
    }

    [TestCase("container")]
    [TestCase("pulled")]
    [TestCase("pulling")]
    [TestCase("buckled")]
    public async Task RecallDetachesContainerOrPulling(string mode)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var transform = server.System<SharedTransformSystem>();
        var containers = server.System<SharedContainerSystem>();
        var pulling = server.System<PullingSystem>();
        var map = await pair.CreateTestMap();
        var entry = map.GridCoords.Offset(new Vector2(10f, 0f));
        var outside = map.GridCoords.Offset(new Vector2(20f, 0f));
        EntityUid target = default, holder = default;
        Container container = default;
        var attached = false;

        await server.WaitPost(() =>
        {
            target = entities.SpawnEntity("MobHuman", entry);
            entities.RemoveComponent<BarotraumaComponent>(target);
            holder = entities.SpawnEntity(mode == "buckled" ? "Chair" : "MobHuman", outside);
            entities.RemoveComponent<BarotraumaComponent>(holder);
            var anomaly = entities.SpawnEntity("SunriseTemporalRecallTest", map.GridCoords);
            var pulse = new AnomalyPulseEvent(anomaly, 1f, 1f, 1f);
            entities.EventBus.RaiseLocalEvent(anomaly, ref pulse, true);
        });

        await pair.RunSeconds(0.7f);
        await server.WaitPost(() =>
        {
            transform.SetCoordinates(target, outside);
            if (mode == "container")
            {
                container = containers.EnsureContainer<Container>(holder, "temporal-test");
                attached = containers.Insert(target, container);
            }
            else if (mode == "pulling")
                attached = pulling.TryStartPull(target, holder);
            else if (mode == "buckled")
                attached = server.System<SharedBuckleSystem>().TryBuckle(target, target, holder);
            else
                attached = pulling.TryStartPull(holder, target);
        });
        await server.WaitAssertion(() => Assert.That(attached, Is.True));

        await pair.RunSeconds(2f);
        await server.WaitAssertion(() =>
        {
            Assert.That(transform.GetWorldPosition(target), Is.EqualTo(transform.ToMapCoordinates(entry).Position));
            if (mode == "container")
                Assert.That(container.Contains(target), Is.False);
            else if (mode == "buckled")
                Assert.That(entities.GetComponent<BuckleComponent>(target).BuckledTo, Is.Null);
            else
            {
                var pulled = mode == "pulling" ? holder : target;
                var puller = mode == "pulling" ? target : holder;
                Assert.That(entities.GetComponent<PullableComponent>(pulled).Puller, Is.Null);
                Assert.That(entities.GetComponent<PullerComponent>(puller).Pulling, Is.Null);
            }
        });
        await pair.CleanReturnAsync();
    }

    [TestCase(false, 0)]
    [TestCase(true, 0)]
    [TestCase(false, 5)]
    [TestCase(true, 5)]
    public async Task ShrinkingWaveRecallsFirstPositionAndDamage(bool aftermath, int initialDamage)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var transform = server.System<SharedTransformSystem>();
        var damage = server.System<DamageableSystem>();
        var map = await pair.CreateTestMap();
        var entry = map.GridCoords.Offset(new Vector2(10f, 0f));
        var moved = map.GridCoords.Offset(new Vector2(20f, 0f));
        EntityUid target = default;

        await server.WaitPost(() =>
        {
            target = entities.SpawnEntity("CrateGenericSteel", entry);
            damage.SetDamage(target, new DamageSpecifier { DamageDict = { ["Blunt"] = initialDamage } });
            if (aftermath)
            {
                var wave = entities.SpawnEntity("SunriseTemporalAnomalyAftermath", map.GridCoords);
                var field = entities.GetComponent<TimeDilationFieldComponent>(wave);
                field.ExpansionSpeed = 30f;
                field.ShrinkDuration = TimeSpan.FromSeconds(1);
                entities.GetComponent<TimedDespawnComponent>(wave).Lifetime = 3f;
                server.System<SharedTimeDilationSystem>().SetFieldRadius((wave, field), 15f);
            }
            else
            {
                var anomaly = entities.SpawnEntity("SunriseTemporalRecallTest", map.GridCoords);
                var pulse = new AnomalyPulseEvent(anomaly, 1f, 1f, 1f);
                entities.EventBus.RaiseLocalEvent(anomaly, ref pulse, true);
            }
        });

        await pair.RunSeconds(0.7f);
        await server.WaitPost(() =>
        {
            transform.SetCoordinates(target, moved);
            damage.SetDamage(target, new DamageSpecifier { DamageDict = { ["Blunt"] = 20 } });
        });
        await pair.RunSeconds(0.2f);
        await server.WaitPost(() => transform.SetCoordinates(target, entry.Offset(Vector2.UnitX)));
        await pair.RunSeconds(0.2f);
        await server.WaitPost(() => transform.SetCoordinates(target, moved));
        await pair.RunSeconds(1f);
        await server.WaitAssertion(() =>
        {
            Assert.That(transform.GetWorldPosition(target), Is.EqualTo(transform.ToMapCoordinates(moved).Position));
            Assert.That(
                damage.GetPositiveDamage((target, entities.GetComponent<DamageableComponent>(target))).GetTotal(),
                Is.EqualTo(FixedPoint2.New(20)));
        });
        await pair.RunSeconds(0.6f);
        await server.WaitAssertion(() =>
        {
            Assert.That(transform.GetWorldPosition(target), Is.EqualTo(transform.ToMapCoordinates(entry).Position));
            Assert.That(
                damage.GetPositiveDamage((target, entities.GetComponent<DamageableComponent>(target))).GetTotal(),
                Is.EqualTo(FixedPoint2.New(initialDamage)));
        });
        await pair.CleanReturnAsync();
    }
}
