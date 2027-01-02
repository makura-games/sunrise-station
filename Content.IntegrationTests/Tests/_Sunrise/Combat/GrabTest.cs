using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Tests.Helpers;
using Content.IntegrationTests.Tests.Interaction;
using Content.Server._Sunrise.Combat.MartialArts.Components;
using Content.Server.Body.Components;
using Content.Server.Body.Systems;
using Content.Server.Zombies;
using Content.Shared._Sunrise.Combat;
using Content.Shared._Sunrise.Combat.MartialArts.Prototypes;
using Content.Shared._Sunrise.Combat.MartialArts.Events;
using Content.Shared._Sunrise.Movement.Carrying;
using Content.Shared._Sunrise.Movement.Pulling;
using Content.Shared.ActionBlocker;
using Content.Shared.Alert;
using Content.Shared.Buckle;
using Content.Shared.CombatMode;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.Gravity;
using Content.Shared.Stunnable;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Inventory;
using Content.Shared.Item.ItemToggle;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Movement.Pulling.Systems;
using Content.Shared.Projectiles;
using Content.Shared.StatusEffectNew;
using Content.Shared.StatusEffectNew.Components;
using Content.Shared.Storage.Components;
using Content.Shared.Storage.EntitySystems;
using Content.Shared.Throwing;
using Content.Shared.Weapons.Melee;
using Content.Shared.Weapons.Melee.Events;
using Content.Shared.Wieldable;
using Robust.Shared.GameObjects;
using Robust.Shared.Physics.Components;

namespace Content.IntegrationTests.Tests._Sunrise.Combat;

public sealed class GrabTest : InteractionTest
{
    private sealed class CombatListenerSystem : TestListenerSystem<SunriseCombatResolvedEvent>;
    private sealed class DamageListenerSystem : TestListenerSystem<SunriseBeforeMeleeDamageEvent>;

    [Test]
    public async Task OnlyDirectWeaponHitCountsAsAnAttack()
    {
        var target = ToServer(await SpawnTarget("MobHuman"));
        var coords = ToServer(TargetCoords);
        var user = await SpawnEntity("MobHuman", coords.Offset(new Vector2(0.5f, 0)));
        var weapon = await SpawnEntity("Crowbar", coords);
        await Server.WaitPost(() =>
        {
            SEntMan.System<SharedCombatModeSystem>().SetInCombatMode(user, true);
            HandSys.TryPickupAnyHand(user, weapon);
            SEntMan.EnsureComponent<TestListenerComponent>(user);
            var melee = SEntMan.GetComponent<MeleeWeaponComponent>(weapon);
            melee.NextAttack = TimeSpan.Zero;
            SEntMan.System<SharedMeleeWeaponSystem>().AttemptLightAttack(user, weapon, melee, target);
            var extra = new Content.Shared.Damage.DamageSpecifier { DamageDict = { ["Blunt"] = 1 } };
            SEntMan.System<DamageableSystem>().ChangeDamage(target, extra, origin: user);
        });
        await Server.WaitAssertion(() =>
        {
            var result = GetEvents<SunriseCombatResolvedEvent>(user).Single();
            Assert.That(result.Action, Is.EqualTo(SunriseCombatAction.WeaponHit));
            Assert.That(result.Weapon, Is.EqualTo(weapon));
            var input = GetEvents<MartialInputEvent>(user).Single().Context;
            Assert.That(input.Source, Is.EqualTo(weapon));
            Assert.That(input.Kind, Is.EqualTo(MartialInput.WeaponHit));
            Assert.That(input.DealtDamage, Is.True);
            AssertEvent<SunriseBeforeMeleeDamageEvent>(user);
        });
    }

    [Test]
    public async Task GrabStagesRepeatAndUnarmedHitHaveDistinctResults()
    {
        var target = ToServer(await SpawnTarget("MobHuman"));
        var holder = await SpawnEntity("MobHuman", ToServer(TargetCoords).Offset(new Vector2(0.6f, 0)));
        var attacked = false;
        await Server.WaitPost(() =>
        {
            SEntMan.EnsureComponent<TestListenerComponent>(holder);
            SEntMan.System<SharedCombatModeSystem>().SetInCombatMode(holder, true);
            Grab(holder, target);
            var blocked = new SunriseGrabInputEvent(target);
            SEntMan.EventBus.RaiseLocalEvent(holder, ref blocked);
            Grab(holder, target);
            Grab(holder, target);
            Grab(holder, target);

            var melee = SEntMan.System<SharedMeleeWeaponSystem>();
            if (!melee.TryGetWeapon(holder, out var weapon, out var component) || weapon != holder)
                return;

            component.NextAttack = TimeSpan.Zero;
            attacked = melee.AttemptLightAttack(holder, weapon, component, target);
        });
        await Server.WaitAssertion(() =>
        {
            var events = GetEvents<SunriseCombatResolvedEvent>(holder).ToArray();
            Assert.That(attacked, Is.True);
            Assert.That(HandSys.CountFreeHands(holder), Is.Zero);
            Assert.That(events.Select(e => e.Action), Is.EqualTo(new[]
            {
                SunriseCombatAction.Grab, SunriseCombatAction.Grab, SunriseCombatAction.Grab,
                SunriseCombatAction.GrabRepeat, SunriseCombatAction.UnarmedHit,
            }));
            Assert.That(events.Select(e => e.ActionId), Is.Unique);
            var inputs = GetEvents<MartialInputEvent>(holder).Select(e => e.Context).ToArray();
            Assert.That(inputs.Select(i => i.ActionId), Is.EqualTo(events.Select(e => e.ActionId)));
            Assert.That(inputs.Select(i => i.Stage), Is.EqualTo(new[]
            {
                SunriseGrabStage.Soft, SunriseGrabStage.Hard, SunriseGrabStage.Suffocate,
                SunriseGrabStage.Suffocate, SunriseGrabStage.Suffocate,
            }));
            Assert.That(inputs.Select(i => i.StageChanged), Is.EqualTo(new[] { true, true, true, false, false }));
            Assert.That(inputs[3].Kind, Is.EqualTo(MartialInput.GrabRepeat));
            Assert.That(SEntMan.HasComponent<MartialRuntimeComponent>(holder), Is.False);
            Assert.That(events[0].PreviousStage, Is.Null);
            Assert.That(events[2].PreviousStage, Is.EqualTo(SunriseGrabStage.Hard));
            Assert.That(events[2].Stage, Is.EqualTo(SunriseGrabStage.Suffocate));
            var before = GetEvents<SunriseBeforeMeleeDamageEvent>(holder).Single();
            Assert.That(before.ActionId, Is.EqualTo(events.Last().ActionId));
            Assert.That(before.Target, Is.EqualTo(target));
        });
    }

    [Test]
    public async Task InternalGrabUpgradeChecksHandsAndOwner()
    {
        var target = ToServer(await SpawnTarget("MobHuman"));
        var coords = ToServer(TargetCoords);
        var holder = await SpawnEntity("MobHuman", coords.Offset(new Vector2(0.5f, 0)));
        var other = await SpawnEntity("MobHuman", coords.Offset(new Vector2(-0.5f, 0)));
        var item = await SpawnEntity("Crowbar", coords);
        var attempts = new List<bool>();
        await Server.WaitPost(() =>
        {
            var grabs = SEntMan.System<SharedGrabSystem>();
            SEntMan.EnsureComponent<TestListenerComponent>(holder);
            var combat = SEntMan.System<SharedCombatModeSystem>();
            combat.SetInCombatMode(holder, true);
            combat.SetInCombatMode(other, true);
            Grab(holder, target);
            HandSys.TryPickupAnyHand(holder, item);
            attempts.Add(grabs.TryTightenGrab(holder, target, SunriseGrabStage.Suffocate));
            HandSys.TryDrop(holder, item);
            attempts.Add(grabs.TryTightenGrab(other, target, SunriseGrabStage.Suffocate));
            attempts.Add(grabs.TryTightenGrab(holder, target, SunriseGrabStage.Suffocate));
            attempts.Add(grabs.TryCombatThrow(other, target, Vector2.UnitX,
                new SunriseCombatThrowSettings(4f, 7f, RequireGrab: false)));
            attempts.Add(grabs.TryCombatThrow(holder, target, Vector2.Zero, new SunriseCombatThrowSettings(4f, 7f)));
        });
        await Server.WaitAssertion(() =>
        {
            Assert.That(attempts, Is.EqualTo(new[] { false, false, true, false, false }));
            Assert.That(HandSys.CountFreeHands(holder), Is.Zero);
            var events = GetEvents<SunriseCombatResolvedEvent>(holder).ToArray();
            Assert.That(events, Has.Length.EqualTo(2));
            Assert.That(events[1].Internal, Is.True);
            Assert.That(GetEvents<MartialInputEvent>(holder).Single().Context.Stage, Is.EqualTo(SunriseGrabStage.Soft));
            Assert.That(events[1].PreviousStage, Is.EqualTo(SunriseGrabStage.Soft));
            Assert.That(events[1].Stage, Is.EqualTo(SunriseGrabStage.Suffocate));
        });
    }

    [Test]
    public async Task MissAndShoveAreNotMeleeHits()
    {
        var target = ToServer(await SpawnTarget("MobHuman"));
        var coords = ToServer(TargetCoords);
        var user = await SpawnEntity("MobHuman", coords);
        await Server.WaitPost(() =>
        {
            SEntMan.EnsureComponent<TestListenerComponent>(user);
            SEntMan.System<SharedCombatModeSystem>().SetInCombatMode(user, true);
            var melee = SEntMan.System<SharedMeleeWeaponSystem>();
            var weapon = SEntMan.GetComponent<MeleeWeaponComponent>(user);
            melee.AttemptLightAttackMiss(user, user, weapon, coords.Offset(Vector2.UnitY));
            weapon.NextAttack = TimeSpan.Zero;
            melee.AttemptDisarmAttack(user, user, weapon, target);
        });
        await Server.WaitAssertion(() =>
        {
            Assert.That(GetEvents<SunriseCombatResolvedEvent>(user).Select(e => e.Action),
                Is.EqualTo(new[] { SunriseCombatAction.Miss, SunriseCombatAction.Disarm }));
            var inputs = GetEvents<MartialInputEvent>(user).Select(e => e.Context).ToArray();
            Assert.That(inputs.Select(input => input.Kind),
                Is.EqualTo(new[] { MartialInput.Miss, MartialInput.Disarm }));
            Assert.That(inputs[0].Target, Is.Null);
            AssertEvent<SunriseBeforeMeleeDamageEvent>(user, count: 0);
        });
    }

    private void Grab(EntityUid holder, EntityUid target)
    {
        SEntMan.GetComponent<MeleeWeaponComponent>(holder).NextAttack = TimeSpan.Zero;
        var input = new SunriseGrabInputEvent(target);
        SEntMan.EventBus.RaiseLocalEvent(holder, ref input);
    }

    private bool Hit(EntityUid holder, EntityUid weapon, EntityUid target, Vector2? direction = null)
    {
        var damage = SEntMan.System<SharedMeleeWeaponSystem>().GetDamage(weapon, holder);
        var hit = new MeleeHitEvent(new List<EntityUid> { target }, holder, weapon, damage, direction);
        SEntMan.EventBus.RaiseLocalEvent(weapon, hit);
        return hit.Handled;
    }

    [TestCase("MobReptilian")]
    [TestCase("MobResomi")]
    public async Task GrabReservesHandsEvenWhenPullingDoesNot(string species)
    {
        var target = ToServer(await SpawnTarget("MobHuman"));
        var holder = await SpawnEntity(species, ToServer(TargetCoords).Offset(new Vector2(0.5f, 0)));
        var hands = new List<int>();
        var visuals = new List<SunriseGrabStage>();
        await Server.WaitPost(() =>
        {
            SEntMan.System<SharedCombatModeSystem>().SetInCombatMode(holder, true);
            foreach (var _ in Enum.GetValues<SunriseGrabStage>())
            {
                Grab(holder, target);
                hands.Add(HandSys.CountFreeHands(holder));
                var animation = SEntMan.GetComponent<ActivePullingAnimationComponent>(target);
                if (animation.Effect is { } effect && SEntMan.System<SharedAppearanceSystem>()
                        .TryGetData<SunriseGrabStage>(effect, SunriseGrabVisuals.Stage, out var visual))
                    visuals.Add(visual);
            }
            SEntMan.System<SharedCombatModeSystem>().SetInCombatMode(holder, false);
        });
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<PullerComponent>(holder).NeedsHands, Is.False);
            Assert.That(hands, Is.EqualTo(new[] { 1, 1, 0 }));
            Assert.That(visuals, Is.EqualTo(Enum.GetValues<SunriseGrabStage>()));
            Assert.That(HandSys.CountFreeHands(holder), Is.EqualTo(2));
            Assert.That(SEntMan.HasComponent<ActivePullingAnimationComponent>(target), Is.False);
        });
    }

    [Test]
    public async Task GrabBlocksCarryingBothParticipantsAndBucklingVictim()
    {
        var target = ToServer(await SpawnTarget("MobHuman"));
        var coords = ToServer(TargetCoords);
        var holder = await SpawnEntity("MobHuman", coords.Offset(new Vector2(0.5f, 0)));
        var carrier = await SpawnEntity("MobHuman", coords.Offset(new Vector2(-0.5f, 0)));
        var chair = await SpawnEntity("Chair", coords);
        var liftHolder = new StartBeingCarryAttemptEvent(carrier);
        var liftTarget = new StartBeingCarryAttemptEvent(carrier);
        var buckled = false;
        await Server.WaitPost(() =>
        {
            SEntMan.System<SharedCombatModeSystem>().SetInCombatMode(holder, true);
            Grab(holder, target);
            SEntMan.EventBus.RaiseLocalEvent(holder, ref liftHolder);
            SEntMan.EventBus.RaiseLocalEvent(target, ref liftTarget);
            buckled = SEntMan.System<SharedBuckleSystem>().TryBuckle(target, target, chair);
        });
        await Server.WaitAssertion(() =>
        {
            Assert.That(liftHolder.Cancelled, Is.True);
            Assert.That(liftTarget.Cancelled, Is.True);
            Assert.That(buckled, Is.False);
            Assert.That(SEntMan.GetComponent<PullableComponent>(target).Puller, Is.EqualTo(holder));
            Assert.That(SEntMan.HasComponent<SunriseGrabbedComponent>(target), Is.True);
        });
    }

    [Test]
    public async Task TableFinisherRequiresTargetedHitAndChoke()
    {
        var target = ToServer(await SpawnTarget("MobHuman"));
        var coords = ToServer(TargetCoords);
        var holder = await SpawnEntity("MobHuman", coords.Offset(new Vector2(0.5f, 0)));
        var table = await SpawnEntity("Table", coords.Offset(new Vector2(0, 0.6f)));
        var results = new List<bool>();
        await Server.WaitPost(() =>
        {
            SEntMan.System<SharedCombatModeSystem>().SetInCombatMode(holder, true);
            Grab(holder, target);
            Grab(holder, target);
            results.Add(Hit(holder, holder, table));
            Grab(holder, target);
            results.Add(Hit(holder, holder, table, Vector2.UnitY));
            results.Add(Hit(holder, holder, table));
            results.Add(Hit(holder, holder, table));
        });
        await Server.WaitAssertion(() =>
        {
            Assert.That(results, Is.EqualTo(new[] { false, false, true, false }));
            Assert.That(SEntMan.HasComponent<SunriseGrabbedComponent>(target), Is.False);
        });
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task StorageFinisherReleasesOnlyOnInsertion(bool fits)
    {
        var target = ToServer(await SpawnTarget("MobHuman"));
        var coords = ToServer(TargetCoords);
        var holder = await SpawnEntity("MobHuman", coords.Offset(new Vector2(0.7f, 0)));
        var closet = await SpawnEntity("ClosetTool", coords.Offset(new Vector2(0, 0.9f)));
        var handled = false;
        await Server.WaitPost(() =>
        {
            var storage = SEntMan.GetComponent<EntityStorageComponent>(closet);
            SEntMan.System<SharedEntityStorageSystem>().OpenStorage((closet, storage), holder);
            if (!fits)
                storage.MaxSize = 0;
            SEntMan.System<SharedCombatModeSystem>().SetInCombatMode(holder, true);
            Grab(holder, target);
            Grab(holder, target);
            handled = Hit(holder, holder, closet);
        });
        await Server.WaitAssertion(() =>
        {
            var storage = SEntMan.GetComponent<EntityStorageComponent>(closet);
            Assert.That(handled, Is.EqualTo(fits));
            Assert.That(storage.Open, Is.EqualTo(!fits));
            Assert.That(storage.Contents.Contains(target), Is.EqualTo(fits));
            Assert.That(SEntMan.HasComponent<SunriseGrabbedComponent>(target), Is.EqualTo(!fits));
            Assert.That(HandSys.CountFreeHands(holder), Is.EqualTo(fits ? 2 : 1));
        });
    }

    [Test]
    public async Task SpearFinisherOnlyHitsHeldVictimAndKeepsWeapon()
    {
        var target = ToServer(await SpawnTarget("MobHuman"));
        var coords = ToServer(TargetCoords);
        var holder = await SpawnEntity("MobHuman", coords.Offset(new Vector2(0.5f, 0)));
        var other = await SpawnEntity("MobHuman", coords.Offset(new Vector2(-0.5f, 0)));
        var spear = await SpawnEntity("Spear", coords);
        var stillGrabbed = false;
        var hitTarget = false;
        await Server.WaitPost(() =>
        {
            SEntMan.System<SharedCombatModeSystem>().SetInCombatMode(holder, true);
            Grab(holder, target);
            Grab(holder, target);
            HandSys.TryPickupAnyHand(holder, spear);
            SEntMan.EnsureComponent<TestListenerComponent>(holder);
            Hit(holder, spear, other);
            stillGrabbed = SEntMan.HasComponent<SunriseGrabbedComponent>(target);
            hitTarget = SEntMan.System<SharedMeleeWeaponSystem>().AttemptLightAttack(holder, spear,
                SEntMan.GetComponent<MeleeWeaponComponent>(spear), target);
        });
        await Server.WaitAssertion(() =>
        {
            Assert.That(stillGrabbed, Is.True);
            AssertEvent<SunriseBeforeMeleeDamageEvent>(holder, count: 0);
            Assert.That(GetEvents<SunriseCombatResolvedEvent>(holder).Single().Action, Is.EqualTo(SunriseCombatAction.Finisher));
            AssertEvent<MartialInputEvent>(holder, count: 0);
            Assert.That(hitTarget, Is.True);
            Assert.That(SEntMan.System<DamageableSystem>().GetTotalDamage(target).Float(), Is.Positive);
            Assert.That(HandSys.IsHolding(holder, spear), Is.True);
            Assert.That(SEntMan.HasComponent<SunriseGrabbedComponent>(target), Is.False);
            Assert.That(SEntMan.HasComponent<KnockedDownComponent>(target), Is.True);
        });
    }

    [TestCase(false, "SurvivalKnife")]
    [TestCase(true, "SurvivalKnife")]
    [TestCase(true, "KitchenKnife")]
    public async Task GrabFinisherReleasesVictim(bool knifeStrike, string prototype)
    {
        await AddGravity();
        var target = ToServer(await SpawnTarget("SunriseCombatUristAverage"));
        var coords = ToServer(TargetCoords);
        var holder = await SpawnEntity("SunriseCombatUristHeavy", coords.Offset(new Vector2(0.5f, 0)));
        var table = await SpawnEntity("Table", coords.Offset(new Vector2(0, 0.6f)));
        var knife = await SpawnEntity(prototype, coords);
        var attackSucceeded = false;
        var pickupResult = true;
        var initialDistanceToTable = 0f;
        var existingMuteEndTime = TimeSpan.Zero;
        await Server.WaitPost(() =>
        {
            if (knifeStrike)
            {
                if (SEntMan.TryGetComponent<EmbeddableProjectileComponent>(knife, out var projectile))
                {
                    projectile.Sound = null;
                    projectile.Offset = Vector2.Zero;
                }

                var statusEffects = SEntMan.System<StatusEffectsSystem>();
                statusEffects.TrySetStatusEffectDuration(target, "StatusEffectMuted", TimeSpan.FromSeconds(60));
                if (statusEffects.TryGetStatusEffect(target, "StatusEffectMuted", out var mutedStatus))
                    existingMuteEndTime = SEntMan.GetComponent<StatusEffectComponent>(mutedStatus.Value).EndEffectTime!.Value;
            }

            SEntMan.System<SharedCombatModeSystem>().SetInCombatMode(holder, true);
            for (var stage = 0; stage < (knifeStrike ? 2 : 3); stage++)
            {
                Grab(holder, target);
            }

            SEntMan.EnsureComponent<TestListenerComponent>(holder);
            if (knifeStrike)
            {
                pickupResult = HandSys.TryPickupAnyHand(holder, knife);
                attackSucceeded = SEntMan.System<SharedMeleeWeaponSystem>().AttemptLightAttack(holder, knife,
                    SEntMan.GetComponent<MeleeWeaponComponent>(knife), target);
            }
            else
            {
                initialDistanceToTable = Vector2.Distance(Transform.GetWorldPosition(target), Transform.GetWorldPosition(table));
                var melee = SEntMan.GetComponent<MeleeWeaponComponent>(holder);
                melee.NextAttack = TimeSpan.Zero;
                attackSucceeded = SEntMan.System<SharedMeleeWeaponSystem>().AttemptLightAttack(holder, holder, melee, table);
            }
        });

        if (knifeStrike)
            await RunTicks(5);

        await Server.WaitAssertion(() =>
        {
            Assert.That(pickupResult, Is.True);
            Assert.That(attackSucceeded, Is.True);
            var result = GetEvents<SunriseCombatResolvedEvent>(holder).Single();
            Assert.That(result.Action, Is.EqualTo(SunriseCombatAction.Finisher));
            Assert.That(result.Target, Is.EqualTo(target));
            AssertEvent<SunriseBeforeMeleeDamageEvent>(holder, count: 0);
            Assert.That(SEntMan.System<DamageableSystem>().GetTotalDamage(target).Float(), Is.Positive);
            Assert.That(SEntMan.HasComponent<SunriseGrabbedComponent>(target), Is.False);
            Assert.That(SEntMan.GetComponent<PullableComponent>(target).Puller, Is.Null);
            Assert.That(SEntMan.HasComponent<KnockedDownComponent>(target), Is.True);
            if (knifeStrike)
            {
                Assert.That(SEntMan.GetComponent<EmbeddableProjectileComponent>(knife).EmbeddedIntoUid, Is.EqualTo(target));
                Assert.That(SEntMan.HasComponent<ThrownItemComponent>(target), Is.True);
                Assert.That(SEntMan.System<Content.Shared.StatusEffectNew.StatusEffectsSystem>().TryGetStatusEffect(target, "StatusEffectMuted", out _), Is.True);
                Assert.That(SEntMan.System<StatusEffectsSystem>().TryGetStatusEffect(target, "StatusEffectMuted", out var mutedStatus), Is.True);
                Assert.That(SEntMan.GetComponent<StatusEffectComponent>(mutedStatus!.Value).EndEffectTime, Is.EqualTo(existingMuteEndTime));
            }
        });

        if (knifeStrike)
        {
            await Server.WaitPost(() => SEntMan.System<SharedProjectileSystem>().EmbedDetach(knife, null));
            await RunTicks(1);
            await Server.WaitAssertion(() =>
            {
                if (prototype == "KitchenKnife")
                {
                    Assert.That(SEntMan.HasComponent<EmbeddableProjectileComponent>(knife), Is.False);
                    return;
                }

                var projectile = SEntMan.GetComponent<EmbeddableProjectileComponent>(knife);
                Assert.That(projectile.EmbeddedIntoUid, Is.Null);
                Assert.That(projectile.Sound, Is.Null);
                Assert.That(projectile.Offset, Is.EqualTo(Vector2.Zero));
            });
        }
        else
        {
            await RunTicks(1);
            await Server.WaitAssertion(() =>
            {
                var distanceToTable = Vector2.Distance(Transform.GetWorldPosition(target), Transform.GetWorldPosition(table));
                Assert.That(distanceToTable, Is.LessThan(initialDistanceToTable - 0.05f));
            });
        }
    }

    [TestCase("ShardGlass")]
    [TestCase("ShardGlassReinforced")]
    [TestCase("ShardGlassPlasma")]
    [TestCase("ShardGlassUranium")]
    [TestCase("ShardGlassClockwork")]
    public async Task ThrownGlassShardIsDeletedOnlyAfterHit(string prototype)
    {
        await AddGravity();
        var start = ToServer(TargetCoords);
        var thrower = await SpawnEntity("MobHuman", start.Offset(new Vector2(-1f, 0f)));
        var target = await SpawnEntity("MobHuman", start.Offset(new Vector2(1f, 0f)));
        var hitShard = await SpawnEntity(prototype, start);
        var missShard = await SpawnEntity(prototype, start.Offset(new Vector2(0f, 3f)));
        await RunTicks(5);

        var hitThrowSucceeded = false;
        var missThrowSucceeded = false;
        var damageBeforeHit = default(Content.Shared.FixedPoint.FixedPoint2);
        var damageAfterHit = default(Content.Shared.FixedPoint.FixedPoint2);
        await Server.WaitPost(() =>
        {
            var throwing = SEntMan.System<ThrowingSystem>();
            hitThrowSucceeded = throwing.TryThrow(hitShard, Vector2.UnitX, 10f, thrower, pushbackRatio: 0f);
            missThrowSucceeded = throwing.TryThrow(missShard, Vector2.UnitY, 10f, thrower, pushbackRatio: 0f);

            var damageable = SEntMan.System<DamageableSystem>();
            damageBeforeHit = damageable.GetTotalDamage(target);
            if (hitThrowSucceeded)
            {
                var thrown = SEntMan.GetComponent<ThrownItemComponent>(hitShard);
                SEntMan.System<ThrownItemSystem>().ThrowCollideInteraction(thrown, hitShard, target);
            }
            damageAfterHit = damageable.GetTotalDamage(target);
        });

        await RunTicks(1);
        await Server.WaitAssertion(() =>
        {
            Assert.That(hitThrowSucceeded, Is.True);
            Assert.That(missThrowSucceeded, Is.True);
            Assert.That(damageAfterHit, Is.GreaterThan(damageBeforeHit));
            Assert.That(SEntMan.Deleted(hitShard), Is.True);
            Assert.That(SEntMan.Deleted(missShard), Is.False);
        });
    }

    [TestCase("ShardGlass")]
    [TestCase("ShardGlassReinforced")]
    [TestCase("ShardGlassPlasma")]
    [TestCase("ShardGlassUranium")]
    [TestCase("ShardGlassClockwork")]
    public async Task MeleeHitDeletesGlassShard(string prototype)
    {
        await AddGravity();
        var start = ToServer(TargetCoords);
        var user = await SpawnEntity("MobHuman", start.Offset(new Vector2(-1f, 0f)));
        var target = await SpawnEntity("MobHuman", start.Offset(new Vector2(1f, 0f)));
        var shard = await SpawnEntity(prototype, start);
        await RunTicks(5);

        await Server.WaitPost(() =>
        {
            Hit(user, shard, target);
        });

        await RunTicks(1);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.Deleted(shard), Is.True);
        });
    }

    private float GetBluntDamage(EntityUid target)
    {
        var damage = SEntMan.System<DamageableSystem>().GetPositiveDamage((target, SEntMan.GetComponent<DamageableComponent>(target)));
        return damage.DamageDict.TryGetValue("Blunt", out var blunt) ? (float) blunt : 0f;
    }

    [TestCase("Heavy", "Light", 2, 50, true)]
    [TestCase("Average", "Average", 3, 34, true)]
    [TestCase("Short", "Tall", 3, 34, true)]
    [TestCase("Light", "Heavy", 4, 25, true)]
    [TestCase("Heavy", "Light", 1, 0, false)]
    public async Task GrabLandingStamina(string attacker, string victim, int throws, int loss, bool gravity)
    {
        if (gravity)
            await AddGravity();
        await AddAtmosphere();
        var start = ToServer(TargetCoords);
        for (var i = 1; i <= 6; i++)
            await SetTile(Plating, SEntMan.GetNetCoordinates(start.Offset(new Vector2(i, 0))), MapData.Grid);

        var netTarget = await SpawnTarget("SunriseCombatUrist" + victim);
        var target = ToServer(netTarget);
        var user = await SpawnEntity("SunriseCombatUrist" + attacker, start.Offset(new Vector2(-0.7f, 0)));
        await RunTicks(5);
        for (var attempt = 1; attempt <= throws; attempt++)
        {
            var previousBlunt = 0f;
            var sign = attempt % 2 == 1 ? 1f : -1f;
            var throwResult = false;
            await Server.WaitPost(() =>
            {
                SEntMan.System<SharedCombatModeSystem>().SetInCombatMode(user, true);
                var pos = Transform.GetWorldPosition(target) - new Vector2(sign * 0.7f, 0);
                Transform.SetWorldPosition((user, SEntMan.GetComponent<TransformComponent>(user)), pos);
                var stages = attempt % 2 == 1 ? 2 : 3;
                for (var i = 0; i < stages; i++)
                {
                    Grab(user, target);
                }

                previousBlunt = GetBluntDamage(target);
                throwResult = HandSys.ThrowHeldItem(user, start.Offset(new Vector2(sign * 6f, 0)));
            });
            await Server.WaitAssertion(() =>
            {
                Assert.That(throwResult, Is.True);
                var flight = SEntMan.GetComponent<ThrownItemComponent>(target);
                Assert.That(flight.SunriseCombatImpact, Is.True);
                Assert.That(flight.SunriseGrabContacts, Is.Empty);
                Assert.That(SEntMan.System<SharedGravitySystem>().IsWeightless(target), Is.EqualTo(!gravity));
            });

            if (gravity)
                await RunTicks((int)Math.Ceiling(1.1 / TickPeriod));
            else
            {
                // Изолируем остановку броска от урона окружения за время полёта.
                await Server.WaitPost(() => SEntMan.System<ThrownItemSystem>().StopThrow(target,
                    SEntMan.GetComponent<ThrownItemComponent>(target)));
            }

            var expected = Math.Min(100f, attempt * loss);
            await Server.WaitAssertion(() =>
            {
                var stamina = SEntMan.GetComponent<StaminaComponent>(target);
                Assert.That(stamina.StaminaDamage, Is.EqualTo(expected).Within(0.01f));
                Assert.That(stamina.Critical, Is.EqualTo(gravity && attempt == throws));
                if (!gravity)
                {
                    Assert.That(SEntMan.HasComponent<ThrownItemComponent>(target), Is.False);
                    Assert.That(SEntMan.HasComponent<KnockedDownComponent>(target), Is.False);
                    Assert.That(GetBluntDamage(target), Is.EqualTo(previousBlunt));
                }
                else
                    Assert.That(GetBluntDamage(target), Is.GreaterThan(previousBlunt));
                Assert.That(SEntMan.GetComponent<StaminaComponent>(user).StaminaDamage, Is.Zero);
            });
            await Client.WaitAssertion(() =>
                Assert.That(CEntMan.GetComponent<StaminaComponent>(ToClient(netTarget)).StaminaDamage, Is.EqualTo(expected).Within(0.01f)));
        }
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task GrabFlightThroughCrowd(bool choke)
    {
        await AddGravity();
        var start = ToServer(TargetCoords);
        for (var i = 1; i <= 6; i++)
            await SetTile(Plating, SEntMan.GetNetCoordinates(start.Offset(new Vector2(i, 0))), MapData.Grid);

        var target = ToServer(await SpawnTarget("SunriseCombatUristAverage"));
        var user = await SpawnEntity("SunriseCombatUristLight", start.Offset(new Vector2(-0.7f, 0)));
        var first = await SpawnEntity("MobHuman", start.Offset(new Vector2(1.4f, 0)));
        var second = await SpawnEntity("MobHuman", start.Offset(new Vector2(3.9f, 0)));
        var aside = await SpawnEntity("MobHuman", start.Offset(new Vector2(2.5f, 1.4f)));
        await RunTicks(5);

        var flightTime = 0d;
        var velocity = 0f;
        var initialBlunt = 0f;
        var initialFirstBlunt = 0f;
        var firstImpactBlunt = 0f;
        var firstAfterRepeat = 0f;
        var contactDamage = 0f;
        var throwResult = false;
        await Server.WaitPost(() =>
        {
            SEntMan.System<SharedCombatModeSystem>().SetInCombatMode(user, true);
            for (var i = 0; i < (choke ? 3 : 2); i++)
            {
                Grab(user, target);
            }

            // На открытой площадке баротравма может добавить тупой урон между столкновениями.
            SEntMan.RemoveComponent<Content.Server.Atmos.Components.BarotraumaComponent>(target);
            initialBlunt = GetBluntDamage(target);
            initialFirstBlunt = GetBluntDamage(first);
            throwResult = HandSys.ThrowHeldItem(user, start.Offset(new Vector2(6f, 0)));
            var flight = SEntMan.GetComponent<ThrownItemComponent>(target);
            flightTime = (flight.LandTime - flight.ThrownTime)!.Value.TotalSeconds;
            velocity = SEntMan.GetComponent<PhysicsComponent>(target).LinearVelocity.X;
        });
        await Server.WaitAssertion(() =>
        {
            Assert.That(throwResult, Is.True);
            Assert.That(flightTime, Is.EqualTo(4d / 7d).Within(0.001));
            Assert.That(velocity, Is.EqualTo(7f).Within(0.05f));
        });

        var firstImpactTicks = (int)Math.Ceiling(0.3 / TickPeriod);
        await RunTicks(firstImpactTicks);
        var firstImpactDamage = 0f;
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.HasComponent<KnockedDownComponent>(first));
            Assert.That(SEntMan.HasComponent<KnockedDownComponent>(second), Is.False);
            firstImpactDamage = GetBluntDamage(target);
            Assert.That(firstImpactDamage, Is.GreaterThan(initialBlunt));
            contactDamage = (float) SEntMan.GetComponent<ThrownItemComponent>(target).SunriseGrabContactDamage;
            Assert.That(contactDamage, Is.Positive);
            var contacts = SEntMan.GetComponent<ThrownItemComponent>(target).SunriseGrabContacts!;
            Assert.That(contacts.Contains(first), Is.True);
            Assert.That(contacts.Contains(second), Is.False);
            firstImpactBlunt = GetBluntDamage(first);
            Assert.That(firstImpactBlunt - initialFirstBlunt, Is.GreaterThanOrEqualTo(contactDamage));
        });

        await Server.WaitPost(() =>
        {
            var flight = SEntMan.GetComponent<ThrownItemComponent>(target);
            SEntMan.System<ThrownItemSystem>().ThrowCollideInteraction(flight, target, first);
            firstAfterRepeat = GetBluntDamage(first);
        });
        await Server.WaitAssertion(() => Assert.That(firstAfterRepeat, Is.EqualTo(firstImpactBlunt)));

        await RunTicks((int)Math.Ceiling(0.65 / TickPeriod) - firstImpactTicks);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.HasComponent<KnockedDownComponent>(first));
            Assert.That(SEntMan.HasComponent<KnockedDownComponent>(second));
            Assert.That(SEntMan.HasComponent<KnockedDownComponent>(aside), Is.False);
            Assert.That(SEntMan.HasComponent<KnockedDownComponent>(user), Is.False);
            var travelled = Transform.GetWorldPosition(target) - Transform.ToMapCoordinates(start).Position;
            Assert.That(travelled.X, Is.GreaterThan(3.7f));
            // Два контакта и приземление расходуют выносливость за один бросок.
            Assert.That(SEntMan.GetComponent<StaminaComponent>(target).StaminaDamage, Is.EqualTo(25f).Within(0.01f));
            Assert.That(GetBluntDamage(target), Is.EqualTo(firstImpactDamage));
            Assert.That(GetBluntDamage(second), Is.GreaterThanOrEqualTo(contactDamage));
        });
    }

    [Test]
    public async Task ChokeUsesRespirationCycle()
    {
        await AddAtmosphere();
        var target = ToServer(await SpawnTarget("SunriseCombatUristAverage"));
        var user = await SpawnEntity("SunriseCombatUristHeavy", ToServer(TargetCoords).Offset(new Vector2(0.7f, 0)));
        var breathing = SEntMan.System<RespiratorSystem>();
        var breathingAfterStages = new bool[3];
        // Сначала синхронизируем обоих участников, затем создаём физическую связь.
        await RunTicks(5);
        await Server.WaitPost(() =>
        {
            SEntMan.System<SharedCombatModeSystem>().SetInCombatMode(user, true);
            var stageIndex = 0;
            foreach (var stage in Enum.GetValues<SunriseGrabStage>())
            {
                Grab(user, target);
                breathingAfterStages[stageIndex++] = breathing.IsBreathing(target);
            }
        });
        await Server.WaitAssertion(() =>
        {
            Assert.That(breathingAfterStages, Is.EqualTo(new[] { true, true, false }));
        });

        await RunTicks((int)Math.Ceiling(2.1 / TickPeriod));
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<RespiratorComponent>(target).SuffocationCycles, Is.GreaterThan(0));
            var damage = SEntMan.System<DamageableSystem>().GetPositiveDamage((target, SEntMan.GetComponent<DamageableComponent>(target)));
            Assert.That(damage.DamageDict.ContainsKey("Asphyxiation"));
        });
        var stopped = false;
        await Server.WaitPost(() =>
        {
            var pulled = SEntMan.GetComponent<PullableComponent>(target);
            stopped = SEntMan.System<PullingSystem>().TryStopPull(target, pulled, user);
        });
        await Server.WaitAssertion(() =>
        {
            Assert.That(stopped, Is.True);
            Assert.That(breathing.IsBreathing(target));
        });
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task CombatImpactIntoWall(bool shove)
    {
        await AddGravity();
        var coords = ToServer(TargetCoords);
        var wallCoords = coords.Offset(Vector2.UnitX);
        await SetTile(Plating, SEntMan.GetNetCoordinates(wallCoords), MapData.Grid);
        var wall = await SpawnEntity("WallSolid", wallCoords);
        var target = ToServer(await SpawnTarget("SunriseCombatUristAverage"));
        var user = await SpawnEntity("SunriseCombatUristHeavy", coords.Offset(new Vector2(-0.65f, 0)));
        var initialDamage = 0f;
        var shoveResult = false;
        var throwResult = false;
        await Server.WaitPost(() =>
        {
            SEntMan.System<SharedCombatModeSystem>().SetInCombatMode(user, true);
            SEntMan.EnsureComponent<TestListenerComponent>(user);
            if (shove)
            {
                var melee = SEntMan.GetComponent<MeleeWeaponComponent>(user);
                shoveResult = SEntMan.System<SharedMeleeWeaponSystem>().AttemptDisarmAttack(user, user, melee, target);
                initialDamage = SEntMan.GetComponent<StaminaComponent>(target).StaminaDamage;
                return;
            }

            Grab(user, target);
            Grab(user, target);
            throwResult = HandSys.ThrowHeldItem(user, coords.Offset(new Vector2(3, 0)));
        });
        await Server.WaitAssertion(() =>
        {
            Assert.That(shove ? shoveResult : throwResult, Is.True);
        });

        await RunTicks((int)Math.Ceiling(0.5 / TickPeriod));
        await Server.WaitAssertion(() =>
        {
            var staminaDamage = SEntMan.GetComponent<StaminaComponent>(target).StaminaDamage;
            AssertEvent<MartialInputEvent>(user, count: shove ? 1 : 2);
            foreach (var uid in new[] { user, target })
            {
                Assert.That(SEntMan.HasComponent<MartialRuntimeComponent>(uid), Is.False);
            }
            if (shove)
                Assert.That(staminaDamage, Is.GreaterThan(initialDamage));
            else
            {
                Assert.That(staminaDamage, Is.EqualTo(50f).Within(0.01f));
                Assert.That(GetBluntDamage(target), Is.Positive);
            }
            var damage = SEntMan.System<DamageableSystem>().GetPositiveDamage((wall, SEntMan.GetComponent<DamageableComponent>(wall)));
            Assert.That(damage.DamageDict.ContainsKey("Structural"), Is.True);
            Assert.That(SEntMan.HasComponent<KnockedDownComponent>(target), Is.True);
        });
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task HardGrabEndsWithThrowOrRescue(bool throwVictim)
    {
        var target = ToServer(await SpawnTarget("SunriseCombatUristAverage"));
        var coords = ToServer(TargetCoords);
        var holder = await SpawnEntity("SunriseCombatUristHeavy", coords.Offset(new Vector2(0.5f, 0)));
        var rescuer = await SpawnEntity("SunriseCombatUristLight", coords.Offset(new Vector2(1f, 0)));
        var throwResult = false;
        var rescueResult = false;
        var stage = SunriseGrabStage.Soft;
        await Server.WaitPost(() =>
        {
            var mode = SEntMan.System<SharedCombatModeSystem>();
            mode.SetInCombatMode(holder, true);
            Grab(holder, target);
            Grab(holder, target);
            stage = SEntMan.GetComponent<SunriseGrabbedComponent>(target).Stage;
            if (throwVictim)
            {
                // Защита, появившаяся после захвата, не запрещает обычный бросок из руки.
                SEntMan.EnsureComponent<SunriseGrabProtectionComponent>(target).PreventsGrab = true;
                throwResult = HandSys.ThrowHeldItem(holder, coords.Offset(new Vector2(-2f, 0)));
            }
            else
            {
                mode.SetInCombatMode(rescuer, true);
                var melee = SEntMan.GetComponent<MeleeWeaponComponent>(rescuer);
                rescueResult = SEntMan.System<SharedMeleeWeaponSystem>().AttemptDisarmAttack(rescuer, rescuer, melee, holder);
            }
        });
        await Server.WaitAssertion(() =>
        {
            Assert.That(stage, Is.EqualTo(SunriseGrabStage.Hard));
            Assert.That(throwVictim ? throwResult : rescueResult, Is.True);
            Assert.That(SEntMan.HasComponent<ThrownItemComponent>(target), Is.EqualTo(throwVictim));
            Assert.That(SEntMan.HasComponent<ThrownItemComponent>(holder), Is.EqualTo(!throwVictim));
            Assert.That(SEntMan.HasComponent<SunriseGrabbedComponent>(target), Is.False);
            Assert.That(HandSys.CountFreeHands(holder), Is.EqualTo(2));
        });
    }

    [Test]
    public async Task HeavyShovesLight()
    {
        var target = ToServer(await SpawnTarget("SunriseCombatUristLight"));
        var user = await SpawnEntity("SunriseCombatUristHeavy", ToServer(TargetCoords));
        var item = await SpawnEntity("Crowbar", ToServer(TargetCoords));
        var pickupResult = false;
        var criticalByHit = new bool[4];
        var itemHeldByHit = new bool[4];
        var staminaByHit = new float[4];
        var hitResults = new bool[4];
        await Server.WaitPost(() =>
        {
            var hands = SEntMan.System<SharedHandsSystem>();
            pickupResult = hands.TryPickupAnyHand(target, item);
            SEntMan.System<SharedCombatModeSystem>().SetInCombatMode(user, true);
            var melee = SEntMan.GetComponent<MeleeWeaponComponent>(user);
            var stamina = SEntMan.GetComponent<StaminaComponent>(target);
            for (var hit = 1; hit <= 4; hit++)
            {
                // Проверяем четыре принятые атаки без восстановления между ними.
                melee.NextAttack = TimeSpan.Zero;
                hitResults[hit - 1] = SEntMan.System<SharedMeleeWeaponSystem>().AttemptDisarmAttack(user, user, melee, target);
                criticalByHit[hit - 1] = stamina.Critical;
                itemHeldByHit[hit - 1] = hands.IsHolding(target, item);
                staminaByHit[hit - 1] = stamina.StaminaDamage;
            }
        });
        await Server.WaitAssertion(() =>
        {
            Assert.That(pickupResult, Is.True);
            Assert.That(hitResults, Is.All.True);
            Assert.That(criticalByHit, Is.EqualTo(new[] { false, false, false, true }));
            Assert.That(itemHeldByHit.Take(3), Is.All.True);
            for (var hit = 0; hit < 3; hit++)
                Assert.That(staminaByHit[hit], Is.EqualTo((hit + 1) * 25f).Within(0.01f));
        });
    }

    [TestCase(true, SunriseGrabStage.Hard)]
    [TestCase(false, SunriseGrabStage.Soft)]
    public async Task GuerillaGlovesOnlyBoostFirstGrabWhenWorn(bool worn, SunriseGrabStage expected)
    {
        var target = ToServer(await SpawnTarget("MobHuman"));
        var holder = await SpawnEntity("MobHuman", ToServer(TargetCoords).Offset(new Vector2(0.5f, 0)));
        var gloves = await SpawnEntity("SunriseClothingHandsGlovesGuerilla", ToServer(TargetCoords));
        var equipped = false;
        await Server.WaitPost(() =>
        {
            equipped = worn
                ? SEntMan.System<InventorySystem>().TryEquip(holder, gloves, "gloves", force: true)
                : HandSys.TryPickupAnyHand(holder, gloves);
            SEntMan.System<SharedCombatModeSystem>().SetInCombatMode(holder, true);
            Grab(holder, target);
        });
        await Server.WaitAssertion(() =>
        {
            Assert.That(equipped, Is.True);
            Assert.That(SEntMan.GetComponent<SunriseGrabbedComponent>(target).Stage, Is.EqualTo(expected));
            Assert.That(HandSys.CountFreeHands(holder), Is.EqualTo(worn ? 1 : 0));
        });
        await Server.WaitPost(() => Grab(holder, target));
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<SunriseGrabbedComponent>(target).Stage, Is.EqualTo(expected + 1));
            Assert.That(HandSys.CountFreeHands(holder), Is.Zero);
        });
    }

    [TestCase("EnergyShield", true)]
    [TestCase("SunriseEnergyShield", true)]
    [TestCase("SunriseEnergyShieldSec", false)]
    public async Task GrabProtectionTracksShieldToggle(string prototype, bool protects)
    {
        var target = ToServer(await SpawnTarget("MobHuman"));
        var user = await SpawnEntity("MobHuman", ToServer(TargetCoords).Offset(new Vector2(0.5f, 0)));
        var shield = await SpawnEntity(prototype, ToServer(TargetCoords));
        var activated = false;
        await Server.WaitPost(() =>
        {
            HandSys.TryPickupAnyHand(target, shield);
            SEntMan.System<SharedCombatModeSystem>().SetInCombatMode(user, true);
            activated = SEntMan.System<ItemToggleSystem>().TryActivate(shield, target);
            Grab(user, target);
        });
        await Server.WaitAssertion(() =>
        {
            Assert.That(activated, Is.True);
            Assert.That(SEntMan.System<AlertsSystem>().IsShowingAlert(target, "SunriseMeleeHandsFull"), Is.EqualTo(protects));
            Assert.That(SEntMan.HasComponent<SunriseGrabbedComponent>(target), Is.EqualTo(!protects));
        });

        if (!protects)
            return;

        var deactivated = false;
        await Server.WaitPost(() =>
        {
            deactivated = SEntMan.System<ItemToggleSystem>().TryDeactivate(shield, target);
            Grab(user, target);
        });
        await Server.WaitAssertion(() =>
        {
            Assert.That(deactivated, Is.True);
            Assert.That(SEntMan.System<AlertsSystem>().IsShowingAlert(target, "SunriseMeleeHandsFull"), Is.False);
            Assert.That(SEntMan.HasComponent<SunriseGrabbedComponent>(target), Is.True);
        });
    }

    [TestCase("WoodenBuckler", "", false, false)]
    [TestCase("RiotShield", "", false, true)]
    [TestCase("SunriseEnergyShield", "", false, true)]
    [TestCase("EnergyShield", "", false, true)]
    [TestCase("SunriseEnergyShieldSec", "", false, true)]
    [TestCase("KitchenKnife", "CombatKnife", false, false)]
    [TestCase("FireAxe", "", true, false)]
    [TestCase("WeaponOilGun", "WeaponOilGun", false, true)]
    [TestCase("RiotShield", "KitchenKnife", false, true)]
    public async Task GrabProtectionDependsOnHeldEquipment(
        string firstItemPrototype,
        string secondItemPrototype,
        bool wieldFirstItem,
        bool canGrab)
    {
        var target = ToServer(await SpawnTarget("SunriseCombatUristAverage"));
        var user = await SpawnEntity("SunriseCombatUristShort", ToServer(TargetCoords));
        var firstItem = await SpawnEntity(firstItemPrototype, ToServer(TargetCoords));
        var secondItem = secondItemPrototype.Length > 0
            ? await SpawnEntity(secondItemPrototype, ToServer(TargetCoords))
            : EntityUid.Invalid;
        var firstItemPickedUp = false;
        var secondItemPickedUp = secondItem == EntityUid.Invalid;
        var firstItemWielded = false;
        var grabHandled = false;
        var wasGrabbed = false;
        var alertShown = false;

        await Server.WaitPost(() =>
        {
            var hands = SEntMan.System<SharedHandsSystem>();
            firstItemPickedUp = hands.TryPickupAnyHand(target, firstItem);
            if (secondItem != EntityUid.Invalid)
                secondItemPickedUp = hands.TryPickupAnyHand(target, secondItem);

            if (wieldFirstItem)
                firstItemWielded = SEntMan.System<SharedWieldableSystem>().TryWield(firstItem, target);

            SEntMan.System<SharedCombatModeSystem>().SetInCombatMode(user, true);
            var input = new SunriseGrabInputEvent(target);
            SEntMan.EventBus.RaiseLocalEvent(user, ref input);
            grabHandled = input.Handled;
            wasGrabbed = SEntMan.GetComponent<PullableComponent>(target).Puller == user;
            alertShown = SEntMan.System<AlertsSystem>().IsShowingAlert(target, "SunriseMeleeHandsFull");
        });

        await Server.WaitAssertion(() =>
        {
            Assert.That(firstItemPickedUp, Is.True);
            Assert.That(secondItemPickedUp, Is.True);
            Assert.That(firstItemWielded, Is.EqualTo(wieldFirstItem));
            Assert.That(grabHandled, Is.True);
            Assert.That(wasGrabbed, Is.EqualTo(canGrab));
            Assert.That(alertShown, Is.EqualTo(!canGrab));
        });

        await Server.WaitPost(() =>
        {
            if (wieldFirstItem)
                SEntMan.System<SharedWieldableSystem>().TryUnwield(firstItem, target);
            else
                HandSys.TryDrop(target, firstItem);
        });
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.System<AlertsSystem>().IsShowingAlert(target, "SunriseMeleeHandsFull"), Is.False);
        });
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task RemovingPullerReleasesGrab(bool zombify)
    {
        var target = ToServer(await SpawnTarget("SunriseCombatUristAverage"));
        var holder = await SpawnEntity("SunriseCombatUristHeavy", ToServer(TargetCoords).Offset(new Vector2(0.5f, 0)));
        await Server.WaitPost(() =>
        {
            SEntMan.System<SharedCombatModeSystem>().SetInCombatMode(holder, true);
            foreach (var _ in Enum.GetValues<SunriseGrabStage>())
            {
                Grab(holder, target);
            }
        });
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<SunriseGrabbedComponent>(target).Stage, Is.EqualTo(SunriseGrabStage.Suffocate));
            Assert.That(SEntMan.System<ActionBlockerSystem>().CanMove(target), Is.False);
        });

        await Server.WaitPost(() =>
        {
            if (zombify)
                SEntMan.System<ZombieSystem>().ZombifyEntity(holder);
            else
                SEntMan.RemoveComponent<PullerComponent>(holder);
        });
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.HasComponent<PullerComponent>(holder), Is.False);
            Assert.That(SEntMan.GetComponent<PullableComponent>(target).Puller, Is.Null);
            Assert.That(SEntMan.HasComponent<SunriseGrabbedComponent>(target), Is.False);
            Assert.That(SEntMan.System<ActionBlockerSystem>().CanMove(target), Is.True);
        });
    }

    [Test]
    public async Task GrabStagesAndRelease()
    {
        var target = ToServer(await SpawnTarget("SunriseCombatUristAverage"));
        var user = await SpawnEntity("SunriseCombatUristShort", ToServer(TargetCoords));
        var third = await SpawnEntity("SunriseCombatUristTall", ToServer(TargetCoords));
        var cuffs = await SpawnEntity("Handcuffs", ToServer(TargetCoords));
        var pickupCuffs = false;
        var dropCuffs = false;
        var initialPullerWasNull = false;
        var grabHandled = new List<bool>();
        var grabbedStages = new List<SunriseGrabStage>();
        var freeHands = new List<int>();
        var takeoverStarted = true;
        var targetReleased = false;
        await Server.WaitPost(() =>
        {
            var hands = SEntMan.System<SharedHandsSystem>();
            var pull = SEntMan.System<PullingSystem>();
            var melee = SEntMan.GetComponent<MeleeWeaponComponent>(user);
            var pulled = SEntMan.GetComponent<PullableComponent>(target);
            SEntMan.System<SharedCombatModeSystem>().SetInCombatMode(user, true);

            void Grab()
            {
                var input = new SunriseGrabInputEvent(target);
                SEntMan.EventBus.RaiseLocalEvent(user, ref input);
                grabHandled.Add(input.Handled);
            }

            pickupCuffs = hands.TryPickupAnyHand(user, cuffs);
            Grab();
            initialPullerWasNull = pulled.Puller == null;
            dropCuffs = hands.TryDrop(user, cuffs);
            Grab();
            Grab();
            grabbedStages.Add(SEntMan.GetComponent<SunriseGrabbedComponent>(target).Stage);
            takeoverStarted = pull.TryStartPull(third, target);
            targetReleased = pull.TryStopPull(target, pulled, target);
            freeHands.Add(hands.CountFreeHands(user));

            foreach (var stage in Enum.GetValues<SunriseGrabStage>())
            {
                melee.NextAttack = TimeSpan.Zero;
                Grab();
                grabbedStages.Add(SEntMan.GetComponent<SunriseGrabbedComponent>(target).Stage);
                freeHands.Add(hands.CountFreeHands(user));
            }

            targetReleased = pull.TryStopPull(target, pulled, user);
            freeHands.Add(hands.CountFreeHands(user));
        });
        await Server.WaitAssertion(() =>
        {
            Assert.That(pickupCuffs, Is.True);
            Assert.That(dropCuffs, Is.True);
            Assert.That(initialPullerWasNull, Is.True);
            Assert.That(grabHandled, Is.All.True);
            Assert.That(grabbedStages, Is.EqualTo(new[]
            {
                SunriseGrabStage.Soft, SunriseGrabStage.Soft, SunriseGrabStage.Hard, SunriseGrabStage.Suffocate,
            }));
            Assert.That(takeoverStarted, Is.False);
            Assert.That(targetReleased, Is.True);
            Assert.That(freeHands, Is.EqualTo(new[] { 2, 1, 1, 0, 2 }));
            Assert.That(SEntMan.HasComponent<SunriseGrabbedComponent>(target), Is.False);
        });
    }
}
