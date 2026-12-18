using System;
using System.Collections.Generic;
using System.Numerics;
using Content.Server.Atmos.Components;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Mind;
using Content.Server.PDA.Ringer;
using Content.Server.Traitor.Uplink;
using Content.Server.Wires;
using Content.Shared._Sunrise.Humanoid;
using Content.Shared._Sunrise.TimeDilation;
using Content.Shared.Anomaly.Components;
using Content.Shared.Atmos.Components;
using Content.Client._Sunrise.Anomaly;
using Robust.Client.Graphics;
using Content.Shared.Body;
using Content.Shared.Body.Components;
using Content.Shared.Body.Systems;
using Content.Shared.Buckle;
using Content.Shared.Buckle.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Cuffs;
using Content.Shared.Cuffs.Components;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.Doors.Components;
using Content.Shared.Doors.Systems;
using Content.Shared.FixedPoint;
using Content.Shared.Fluids.Components;
using Content.Shared.Gibbing;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Humanoid;
using Content.Shared.Implants;
using Content.Shared.Implants.Components;
using Content.Shared.Inventory;
using Content.Shared.Materials;
using Content.Shared.Mind;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Movement.Pulling.Systems;
using Content.Shared.Movement.Systems;
using Content.Shared.Nutrition.Components;
using Content.Shared.Nutrition.EntitySystems;
using Content.Shared.Power.Components;
using Content.Shared.Power.EntitySystems;
using Content.Shared.Stacks;
using Content.Shared.StatusEffectNew;
using Content.Shared.Storage;
using Content.Shared.Storage.Components;
using Content.Shared.Storage.EntitySystems;
using Content.Shared.Store;
using Content.Shared.Store.Components;
using Content.Shared.Temperature.Components;
using Content.Shared.Temperature.Systems;
using Content.Shared.Tools.Components;
using Content.Shared.Tools.Systems;
using Content.Shared.Weapons.Ranged;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Events;
using Content.Shared.Weapons.Ranged.Systems;
using Content.Shared.Wires;
using Robust.Shared.Containers;
using Robust.Shared.Enums;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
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

    [Test]
    public async Task RecallRestoresStrippedClothingBackpackAndHeldGun()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var transform = server.System<SharedTransformSystem>();
        var inventory = server.System<InventorySystem>();
        var hands = server.System<SharedHandsSystem>();
        var storage = server.System<SharedStorageSystem>();
        var map = await pair.CreateTestMap();
        var entry = map.GridCoords.Offset(new Vector2(2f, 0f));
        var outside = map.GridCoords.Offset(new Vector2(25f, 0f));
        EntityUid target = default, jumpsuit = default, backpack = default, crowbar = default, gun = default;

        await server.WaitPost(() =>
        {
            target = entities.SpawnEntity("MobHuman", entry);
            entities.RemoveComponent<BarotraumaComponent>(target);
            jumpsuit = entities.SpawnEntity("ClothingUniformJumpsuitColorBlue", entry);
            backpack = entities.SpawnEntity("ClothingBackpack", entry);
            crowbar = entities.SpawnEntity("Crowbar", entry);
            gun = entities.SpawnEntity("WeaponRevolverInspector", entry);

            Assert.That(inventory.TryEquip(target, jumpsuit, "jumpsuit", silent: true, force: true), Is.True);
            Assert.That(inventory.TryEquip(target, backpack, "back", silent: true, force: true), Is.True);
            Assert.That(storage.Insert(backpack, crowbar, out _, playSound: false), Is.True);
            Assert.That(hands.TryPickupAnyHand(target, gun, checkActionBlocker: false, animate: false), Is.True);

            var anomaly = entities.SpawnEntity("SunriseTemporalRecallTest", map.GridCoords);
            var pulse = new AnomalyPulseEvent(anomaly, 1f, 1f, 1f);
            entities.EventBus.RaiseLocalEvent(anomaly, ref pulse, true);

            // Раздеваем, вытряхиваем рюкзак и выбрасываем оружие далеко за пределы волны.
            Assert.That(inventory.TryUnequip(target, "jumpsuit", out _, silent: true, force: true), Is.True);
            Assert.That(inventory.TryUnequip(target, "back", out _, silent: true, force: true), Is.True);
            Assert.That(hands.TryDrop(target, gun, checkActionBlocker: false), Is.True);
            transform.SetCoordinates(jumpsuit, outside);
            transform.SetCoordinates(backpack, outside);
            server.System<SharedContainerSystem>().TryRemoveFromContainer(crowbar, force: true);
            transform.SetCoordinates(crowbar, outside);
            transform.SetCoordinates(gun, outside);
        });

        await pair.RunSeconds(3.2f);
        await server.WaitAssertion(() =>
        {
            Assert.That(inventory.TryGetSlotEntity(target, "jumpsuit", out var wornJumpsuit), Is.True);
            Assert.That(wornJumpsuit, Is.EqualTo(jumpsuit));
            Assert.That(inventory.TryGetSlotEntity(target, "back", out var wornBack), Is.True);
            Assert.That(wornBack, Is.EqualTo(backpack));
            Assert.That(entities.GetComponent<StorageComponent>(backpack).StoredItems.ContainsKey(crowbar), Is.True);
            Assert.That(hands.IsHolding(target, gun, out _), Is.True);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task RecallRespawnsGibbedHumanWithOrgansProfileMindAndEquipment()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var transform = server.System<SharedTransformSystem>();
        var inventory = server.System<InventorySystem>();
        var hands = server.System<SharedHandsSystem>();
        var minds = server.System<MindSystem>();
        var meta = server.System<MetaDataSystem>();
        var map = await pair.CreateTestMap();
        var entry = map.GridCoords.Offset(new Vector2(2f, 0f));
        EntityUid target = default, jumpsuit = default, gun = default, mindId = default;
        var initialOrganCount = 0;

        await server.WaitPost(() =>
        {
            target = entities.SpawnEntity("MobHuman", entry);
            entities.RemoveComponent<BarotraumaComponent>(target);
            meta.SetEntityName(target, "Temporal Test Victim");
            server.System<SunriseHumanoidBodySystem>().ApplyHumanoidProfileData(
                target,
                "Human",
                Sex.Female,
                Gender.Female,
                33,
                "HumanFemale");
            jumpsuit = entities.SpawnEntity("ClothingUniformJumpsuitColorBlue", entry);
            gun = entities.SpawnEntity("WeaponRevolverInspector", entry);
            Assert.That(inventory.TryEquip(target, jumpsuit, "jumpsuit", silent: true, force: true), Is.True);
            Assert.That(hands.TryPickupAnyHand(target, gun, checkActionBlocker: false, animate: false), Is.True);

            var mind = minds.CreateMind(null, "Temporal Test Victim");
            mindId = mind.Owner;
            minds.TransferTo(mindId, target);
            initialOrganCount = entities.GetComponent<BodyComponent>(target).Organs!.ContainedEntities.Count;

            var anomaly = entities.SpawnEntity("SunriseTemporalRecallTest", map.GridCoords);
            var pulse = new AnomalyPulseEvent(anomaly, 1f, 1f, 1f);
            entities.EventBus.RaiseLocalEvent(anomaly, ref pulse, true);

            // Гибнем человека и удаляем выпавшие органы и одежду (имитация съедения/уничтожения).
            var giblets = server.System<GibbingSystem>().Gib(target);
            foreach (var giblet in giblets)
                entities.QueueDeleteEntity(giblet);
            entities.QueueDeleteEntity(jumpsuit);
            entities.QueueDeleteEntity(gun);
        });

        await pair.RunSeconds(3.2f);
        await server.WaitAssertion(() =>
        {
            Assert.That(entities.Deleted(target), Is.True);
            var mindComp = entities.GetComponent<Shared.Mind.MindComponent>(mindId);
            Assert.That(mindComp.OwnedEntity, Is.Not.Null);
            var restored = mindComp.OwnedEntity!.Value;
            Assert.That(entities.Deleted(restored), Is.False);
            Assert.That(transform.GetWorldPosition(restored), Is.EqualTo(transform.ToMapCoordinates(entry).Position));
            Assert.That(entities.GetComponent<MetaDataComponent>(restored).EntityName, Is.EqualTo("Temporal Test Victim"));

            var profile = entities.GetComponent<HumanoidProfileComponent>(restored);
            Assert.That(profile.Sex, Is.EqualTo(Sex.Female));
            Assert.That(profile.Age, Is.EqualTo(33));

            var body = entities.GetComponent<BodyComponent>(restored);
            Assert.That(body.Organs!.ContainedEntities.Count, Is.EqualTo(initialOrganCount));

            Assert.That(inventory.TryGetSlotEntity(restored, "jumpsuit", out var wornJumpsuit), Is.True);
            Assert.That(entities.GetComponent<MetaDataComponent>(wornJumpsuit!.Value).EntityPrototype?.ID,
                Is.EqualTo("ClothingUniformJumpsuitColorBlue"));
            Assert.That(hands.TryGetActiveItem(restored, out var heldGun), Is.True);
            Assert.That(entities.GetComponent<MetaDataComponent>(heldGun!.Value).EntityPrototype?.ID,
                Is.EqualTo("WeaponRevolverInspector"));
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task RecallRestoresDeletedConsumablesAmmoLatheMaterialsAndUplinkTc()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var stackSys = server.System<SharedStackSystem>();
        var matSys = server.System<SharedMaterialStorageSystem>();
        var solSys = server.System<SharedSolutionContainerSystem>();
        var batterySys = server.System<SharedBatterySystem>();
        var gunSys = server.System<SharedGunSystem>();
        var inventory = server.System<InventorySystem>();
        var map = await pair.CreateTestMap();
        var entry = map.GridCoords.Offset(new Vector2(2f, 0f));

        EntityUid lathe = default, stack = default, burger = default, mag = default, revolver = default, laser = default, pda = default, storeUid = default;
        FixedPoint2 burgerVolume = default;
        float laserMaxCharge = 0f;
        int magCapacity = 0;

        await server.WaitPost(() =>
        {
            lathe = entities.SpawnEntity("Protolathe", entry);
            Assert.That(matSys.TryChangeMaterialAmount(lathe, "Steel", 1000), Is.True);

            stack = entities.SpawnEntity("SheetSteel", entry);
            stackSys.SetCount((stack, null), 10);

            burger = entities.SpawnEntity("FoodBurgerCheese", entry);
            Assert.That(solSys.TryGetSolution(burger, "food", out var burgerSol), Is.True);
            burgerVolume = burgerSol!.Value.Comp.Solution.Volume;

            mag = entities.SpawnEntity("MagazinePistol", entry);
            magCapacity = entities.GetComponent<BallisticAmmoProviderComponent>(mag).Count;

            revolver = entities.SpawnEntity("WeaponRevolverInspector", entry);

            laser = entities.SpawnEntity("WeaponLaserCarbine", entry);
            laserMaxCharge = batterySys.GetCharge((laser, entities.GetComponent<BatteryComponent>(laser)));

            var agent = entities.SpawnEntity("MobHuman", entry);
            entities.RemoveComponent<BarotraumaComponent>(agent);
            var minds = server.System<MindSystem>();
            var agentMind = minds.CreateMind(null, "Agent");
            minds.TransferTo(agentMind, agent);
            pda = entities.SpawnEntity("PassengerPDA", entry);
            Assert.That(inventory.TryEquip(agent, pda, "id", silent: true, force: true), Is.True);
            var uplinkResult = server.System<UplinkSystem>().AddUplink(agent, FixedPoint2.New(20), out var code);
            Assert.That(uplinkResult, Is.EqualTo(AddUplinkResult.Pda));
            Assert.That(server.System<RingerSystem>().TryMatchRingtoneToStore(code!, out var matchedStore, pda), Is.True);
            storeUid = matchedStore!.Value;
            server.System<SharedStoreSystem>().SetRemoteStore(pda, storeUid);

            var anomaly = entities.SpawnEntity("SunriseTemporalRecallTest", map.GridCoords);
            var pulse = new AnomalyPulseEvent(anomaly, 1f, 1f, 1f);
            entities.EventBus.RaiseLocalEvent(anomaly, ref pulse, true);

            // Тратим материалы в лате, сжигаем стек в ноль, съедаем бургер, тратим патроны, батарею и ТК.
            Assert.That(matSys.TryChangeMaterialAmount(lathe, "Steel", -600), Is.True);
            stackSys.SetCount((stack, null), 0);
            entities.QueueDeleteEntity(burger);
            gunSys.SetBallisticUnspawned((mag, entities.GetComponent<BallisticAmmoProviderComponent>(mag)), 0);
            var takeAmmo = new TakeAmmoEvent(6, new List<(EntityUid?, IShootable)>(), entry, null);
            entities.EventBus.RaiseLocalEvent(revolver, takeAmmo);
            batterySys.SetCharge(laser, 0f);
            entities.GetComponent<StoreComponent>(storeUid).Balance["Telecrystal"] = FixedPoint2.New(4);
        });

        await pair.RunSeconds(3.2f);
        await server.WaitAssertion(() =>
        {
            Assert.That(matSys.GetMaterialAmount(lathe, "Steel"), Is.EqualTo(1000));

            Assert.That(entities.GetComponent<BallisticAmmoProviderComponent>(mag).Count, Is.EqualTo(magCapacity));
            var revolverAmmo = new GetAmmoCountEvent();
            entities.EventBus.RaiseLocalEvent(revolver, ref revolverAmmo);
            Assert.That(revolverAmmo.Count, Is.EqualTo(6));

            Assert.That(batterySys.GetCharge((laser, entities.GetComponent<BatteryComponent>(laser))),
                Is.EqualTo(laserMaxCharge).Within(0.01f));
            Assert.That(entities.GetComponent<StoreComponent>(storeUid).Balance["Telecrystal"], Is.EqualTo(FixedPoint2.New(20)));

            var foundSteel = false;
            var stacks = entities.EntityQueryEnumerator<StackComponent, MetaDataComponent>();
            while (stacks.MoveNext(out var uid, out var comp, out var stackMeta))
            {
                if (stackMeta.EntityPrototype?.ID == "SheetSteel" && !entities.Deleted(uid) && comp.Count == 10)
                    foundSteel = true;
            }
            Assert.That(foundSteel, Is.True, "Потраченный в ноль стек стали должен пересоздаться с исходным количеством.");

            var foundBurger = false;
            var edibles = entities.EntityQueryEnumerator<EdibleComponent, MetaDataComponent>();
            while (edibles.MoveNext(out var uid, out _, out var foodMeta))
            {
                if (foodMeta.EntityPrototype?.ID == "FoodBurgerCheese" &&
                    !entities.Deleted(uid) &&
                    solSys.TryGetSolution(uid, "food", out var restoredSol) &&
                    restoredSol.Value.Comp.Solution.Volume == burgerVolume)
                {
                    foundBurger = true;
                }
            }
            Assert.That(foundBurger, Is.True, "Удалённая еда должна пересоздаться с сохранённым раствором.");
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task RecallVisualEffectActivatesAndFadesOnClientInStrongTimeDilation()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var client = pair.Client;
        var entities = server.EntMan;
        var map = await pair.CreateTestMap();
        var transform = server.System<SharedTransformSystem>();
        var overlayManager = client.ResolveDependency<IOverlayManager>();
        var originalBody = pair.Player?.AttachedEntity;
        EntityUid target = default;
        var entry = map.GridCoords.Offset(new Vector2(2f, 0f));

        try
        {
            await server.WaitPost(() =>
            {
                var observer = entities.SpawnEntity(null, map.GridCoords);
                server.PlayerMan.SetAttachedEntity(pair.Player!, observer);
                entities.SpawnEntity("SunriseTemporalRecallFeedbackSlowFieldTest", map.GridCoords);
                target = entities.SpawnEntity("CrateGenericSteel", entry);
                var anomaly = entities.SpawnEntity("SunriseTemporalRecallTest", map.GridCoords);
                var pulse = new AnomalyPulseEvent(anomaly, 1f, 1f, 1f);
                entities.EventBus.RaiseLocalEvent(anomaly, ref pulse, true);
                transform.SetCoordinates(target, entry.Offset(Vector2.UnitX));
            });

            var activated = false;
            for (var i = 0; i < 150; i++)
            {
                await pair.RunTicksSync(2);
                await client.WaitAssertion(() =>
                {
                    if (overlayManager.HasOverlay<TemporalRecallOverlay>())
                        activated = true;
                });
                if (activated)
                    break;
            }

            Assert.That(activated, Is.True, "Клиентский оверлей эффекта возврата должен активироваться при откате.");

            await pair.RunSeconds(1.0f);
            await client.WaitAssertion(() =>
                Assert.That(overlayManager.HasOverlay<TemporalRecallOverlay>(), Is.False,
                    "Клиентский эффект возврата должен затухать и снимать оверлей даже в поле замедления времени."));
        }
        finally
        {
            await server.WaitPost(() =>
                server.PlayerMan.SetAttachedEntity(pair.Player!,
                    originalBody is { } uid && entities.EntityExists(uid) ? uid : null));
        }

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task GibbedPlayerReturnsMindAndOrgansAndRewindsPostPulsePuddles()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var map = await pair.CreateTestMap();
        var mindSys = server.System<MindSystem>();
        var gibSys = server.System<GibbingSystem>();
        var entry = map.GridCoords.Offset(new Vector2(2f, 0f));
        var oldPuddleCoords = map.GridCoords.Offset(new Vector2(-2f, 0f));

        EntityUid mindId = default;
        EntityUid prePuddle = default;
        EntityUid gibPuddle = default;
        EntityUid originalBrain = default;

        await server.WaitPost(() =>
        {
            prePuddle = entities.SpawnEntity("PuddleBlood", oldPuddleCoords);
            var human = entities.SpawnEntity("MobHuman", entry);
            var body = entities.GetComponent<BodyComponent>(human);
            foreach (var organ in body.Organs!.ContainedEntities)
            {
                if (entities.HasComponent<BrainComponent>(organ))
                {
                    originalBrain = organ;
                    break;
                }
            }

            mindId = mindSys.CreateMind(null, "GibTest");
            mindSys.TransferTo(mindId, human);

            var anomaly = entities.SpawnEntity("SunriseTemporalRecallTest", map.GridCoords);
            var pulse = new AnomalyPulseEvent(anomaly, 1f, 1f, 1f);
            entities.EventBus.RaiseLocalEvent(anomaly, ref pulse, true);

            // Имитируем гибирование (разум уходит в выпавший мозг) и появление лужи крови после начала пульса.
            gibSys.Gib(human, dropGiblets: true);
            gibPuddle = entities.SpawnEntity("PuddleBlood", entry);
            entities.QueueDeleteEntity(prePuddle);
        });

        await pair.RunSeconds(3.2f);
        await server.WaitAssertion(() =>
        {
            var mind = entities.GetComponent<MindComponent>(mindId);
            Assert.That(mind.OwnedEntity, Is.Not.Null);
            Assert.That(entities.HasComponent<BrainComponent>(mind.OwnedEntity.Value), Is.False,
                "Разум не должен оставаться в мозгу на полу после отката гиба.");
            Assert.That(entities.HasComponent<BodyComponent>(mind.OwnedEntity.Value), Is.True,
                "Разум должен вернуться в восстановленное тело.");

            var restoredBody = entities.GetComponent<BodyComponent>(mind.OwnedEntity.Value);
            Assert.That(restoredBody.Organs!.Contains(originalBrain), Is.True,
                "Исходный мозг должен вернуться обратно в восстановленное тело.");

            var organs = entities.EntityQueryEnumerator<OrganComponent, MetaDataComponent>();
            while (organs.MoveNext(out var organUid, out _, out var meta))
            {
                Assert.That((meta.Flags & MetaDataFlags.InContainer) != 0, Is.True,
                    $"Орган {meta.EntityPrototype?.ID} ({organUid}) не должен оставаться на полу после отката гиба.");
            }

            Assert.That(entities.Deleted(gibPuddle) || entities.IsQueuedForDeletion(gibPuddle), Is.True,
                "Лужа крови, появившаяся во время пульса, должна исчезнуть при откате.");

            var puddleCount = 0;
            var puddles = entities.EntityQueryEnumerator<PuddleComponent, MetaDataComponent>();
            while (puddles.MoveNext(out var uid, out _, out _))
            {
                if (!entities.Deleted(uid) && !entities.IsQueuedForDeletion(uid))
                    puddleCount++;
            }

            Assert.That(puddleCount, Is.EqualTo(1),
                "Существовавшая до пульса и вытертая лужа должна восстановиться, а лужа от гиба — удалиться.");
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task RecallRestoresCheapStatesLiveAppearanceAndImplants()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var map = await pair.CreateTestMap();
        var transform = server.System<SharedTransformSystem>();
        var buckleSys = server.System<SharedBuckleSystem>();
        var cuffsSys = server.System<SharedCuffableSystem>();
        var storageSys = server.System<SharedEntityStorageSystem>();
        var weldSys = server.System<WeldableSystem>();
        var flammableSys = server.System<FlammableSystem>();
        var doorSys = server.System<SharedDoorSystem>();
        var wiresSys = server.System<WiresSystem>();
        var implantsSys = server.System<SharedSubdermalImplantSystem>();
        var sunriseBodySys = server.System<SunriseHumanoidBodySystem>();

        var center = map.GridCoords;
        EntityUid chair = default, human = default, cuffs = default;
        EntityUid locker = default, lockerItem = default, tank = default, airlock = default, implant = default;
        var originalRotation = Angle.FromDegrees(90);
        float originalTankMoles = 0f;

        await server.WaitPost(() =>
        {
            chair = entities.SpawnEntity("Chair", center.Offset(new Vector2(2f, 0f)));
            transform.SetLocalRotation(chair, originalRotation);

            human = entities.SpawnEntity("MobHuman", center.Offset(new Vector2(2f, 0f)));
            implant = implantsSys.AddImplant(human, "StorageImplant")!.Value;
            sunriseBodySys.ApplyHumanoidProfileData(
                human,
                "Human",
                Sex.Female,
                Robust.Shared.Enums.Gender.Female,
                28,
                "HumanFemale");
            cuffs = entities.SpawnEntity("Handcuffs", center.Offset(new Vector2(2f, 0f)));
            Assert.That(cuffsSys.TryCuffingNow(human, human, cuffs), Is.True);
            Assert.That(buckleSys.TryBuckle(human, null, chair, popup: false), Is.True);

            locker = entities.SpawnEntity("CrateGenericSteel", center.Offset(new Vector2(-2f, 0f)));
            lockerItem = entities.SpawnEntity("Crowbar", center.Offset(new Vector2(-2f, 0f)));
            Assert.That(storageSys.Insert(lockerItem, locker), Is.True);
            storageSys.RestoreRecallOpenState((locker, entities.GetComponent<EntityStorageComponent>(locker)), false);

            tank = entities.SpawnEntity("OxygenTankFilled", center.Offset(new Vector2(0f, 2f)));
            originalTankMoles = entities.GetComponent<GasTankComponent>(tank).Air.TotalMoles;

            airlock = entities.SpawnEntity("Airlock", center.Offset(new Vector2(0f, -2f)));
            doorSys.SetState(airlock, DoorState.Open);

            var anomaly = entities.SpawnEntity("SunriseTemporalRecallTest", center);
            var pulse = new AnomalyPulseEvent(anomaly, 1f, 1f, 1f);
            entities.EventBus.RaiseLocalEvent(anomaly, ref pulse, true);

            // Мутации, поджог, снятие наручников и отстёгивание, разворот стула, удаление импланта.
            transform.SetLocalRotation(chair, Angle.FromDegrees(180));
            buckleSys.Unbuckle(human, human);
            cuffsSys.Uncuff(human, human, cuffs);
            implantsSys.ForceRemove((human, null), implant);
            sunriseBodySys.ApplyHumanoidProfileData(
                human,
                "Reptilian",
                Sex.Male,
                Robust.Shared.Enums.Gender.Male,
                60,
                "Reptilian");
            flammableSys.AdjustFireStacks(human, 5f, ignite: true);

            // Вскрываем шкаф, достаём лом, завариваем; стравливаем баллон; закрываем и завариваем шлюз, режем провода.
            storageSys.OpenStorage(locker);
            transform.SetCoordinates(lockerItem, center.Offset(new Vector2(-3f, 0f)));
            weldSys.SetWeldedState(locker, true);
            entities.GetComponent<GasTankComponent>(tank).Air.Clear();
            doorSys.SetState(airlock, DoorState.Closed);
            weldSys.SetWeldedState(airlock, true);
            var wiresComp = entities.GetComponent<WiresComponent>(airlock);
            wiresSys.TogglePanel(airlock, entities.GetComponent<WiresPanelComponent>(airlock), true);
            foreach (var wire in wiresComp.WiresList)
            {
                wire.Action?.Cut(human, wire);
                wire.IsCut = true;
            }
        });

        await pair.RunSeconds(3.2f);
        await server.WaitAssertion(() =>
        {
            Assert.That(entities.GetComponent<TransformComponent>(chair).LocalRotation.Theta,
                Is.EqualTo(originalRotation.Theta).Within(0.01));
            Assert.That(entities.GetComponent<BuckleComponent>(human).BuckledTo, Is.EqualTo(chair));
            Assert.That(cuffsSys.IsCuffedWith((human, entities.GetComponent<CuffableComponent>(human)), cuffs), Is.True);

            var profile = entities.GetComponent<HumanoidProfileComponent>(human);
            Assert.That(profile.Species.Id, Is.EqualTo("Human"));
            Assert.That(profile.Age, Is.EqualTo(28));
            Assert.That(entities.GetComponent<ImplantedComponent>(human).ImplantContainer.ContainedEntities.Count,
                Is.EqualTo(1));
            Assert.That(entities.GetComponent<FlammableComponent>(human).OnFire, Is.False);
            Assert.That(entities.GetComponent<FlammableComponent>(human).FireStacks, Is.EqualTo(0f));

            var lockerComp = entities.GetComponent<EntityStorageComponent>(locker);
            Assert.That(lockerComp.Open, Is.False);
            Assert.That(lockerComp.Contents.Contains(lockerItem), Is.True);
            Assert.That(entities.GetComponent<WeldableComponent>(locker).IsWelded, Is.False);

            Assert.That(entities.GetComponent<GasTankComponent>(tank).Air.TotalMoles,
                Is.EqualTo(originalTankMoles).Within(0.01f));

            Assert.That(entities.GetComponent<WeldableComponent>(airlock).IsWelded, Is.False);
            Assert.That(entities.GetComponent<DoorComponent>(airlock).State, Is.EqualTo(DoorState.Open));
            Assert.That(entities.GetComponent<WiresPanelComponent>(airlock).Open, Is.False);
            foreach (var wire in entities.GetComponent<WiresComponent>(airlock).WiresList)
                Assert.That(wire.IsCut, Is.False);
        });
        await pair.CleanReturnAsync();
    }
}
