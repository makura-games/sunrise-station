using System;
using System.Numerics;
using Content.IntegrationTests.Tests.Interaction;
using Content.Server.Body.Components;
using Content.Server.Body.Systems;
using Content.Shared._Sunrise.Combat;
using Content.Shared.CombatMode;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.Stunnable;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Movement.Pulling.Systems;
using Content.Shared.Throwing;
using Content.Shared.Weapons.Melee;
using Robust.Shared.GameObjects;
using Robust.Shared.Physics.Components;

namespace Content.IntegrationTests.Tests._Sunrise.Combat;

public sealed class GrabTest : InteractionTest
{
    [TestCase(false)]
    [TestCase(true)]
    public async Task GrabFinisherReleasesVictim(bool knifeStrike)
    {
        await AddGravity();
        var target = ToServer(await SpawnTarget("SunriseCombatUristAverage"));
        var coords = ToServer(TargetCoords);
        var holder = await SpawnEntity("SunriseCombatUristHeavy", coords.Offset(new Vector2(0.5f, 0)));
        var table = await SpawnEntity("Table", coords.Offset(new Vector2(0, 0.6f)));
        var knife = await SpawnEntity("SurvivalKnife", coords);
        await Server.WaitAssertion(() =>
        {
            SEntMan.System<SharedCombatModeSystem>().SetInCombatMode(holder, true);
            for (var stage = 0; stage < (knifeStrike ? 2 : 3); stage++)
            {
                SEntMan.GetComponent<MeleeWeaponComponent>(holder).NextAttack = TimeSpan.Zero;
                var input = new SunriseGrabInputEvent(target);
                SEntMan.EventBus.RaiseLocalEvent(holder, ref input);
            }

            var weapon = knifeStrike ? knife : holder;
            if (knifeStrike)
                Assert.That(HandSys.TryPickupAnyHand(holder, knife), Is.True);
            var damage = SEntMan.System<SharedMeleeWeaponSystem>().GetDamage(weapon, holder);
            var hit = new Content.Shared.Weapons.Melee.Events.MeleeHitEvent(
                new System.Collections.Generic.List<EntityUid> { knifeStrike ? target : table }, holder, weapon, damage, null);
            SEntMan.EventBus.RaiseLocalEvent(weapon, hit);
            Assert.That(SEntMan.HasComponent<SunriseGrabbedComponent>(target), Is.False);
            Assert.That(SEntMan.GetComponent<PullableComponent>(target).Puller, Is.Null);
            Assert.That(SEntMan.HasComponent<KnockedDownComponent>(target), Is.True);
            if (knifeStrike)
            {
                Assert.That(hit.Handled, Is.True);
                Assert.That(SEntMan.GetComponent<Content.Shared.Projectiles.EmbeddableProjectileComponent>(knife).EmbeddedIntoUid, Is.EqualTo(target));
                Assert.That(SEntMan.HasComponent<ThrownItemComponent>(target), Is.True);
                Assert.That(SEntMan.System<Content.Shared.StatusEffectNew.StatusEffectsSystem>().TryGetStatusEffect(target, "StatusEffectMuted", out _), Is.True);
            }
            else
                Assert.That(Transform.GetWorldPosition(target), Is.EqualTo(Transform.GetWorldPosition(table)));
        });
    }

    [TestCase("Heavy", "Light", 2, 50)]
    [TestCase("Average", "Average", 3, 34)]
    [TestCase("Short", "Tall", 3, 34)]
    [TestCase("Light", "Heavy", 4, 25)]
    public async Task GrabLandingStamina(string attacker, string victim, int throws, int loss)
    {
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
            var sign = attempt % 2 == 1 ? 1f : -1f;
            await Server.WaitAssertion(() =>
            {
                SEntMan.System<SharedCombatModeSystem>().SetInCombatMode(user, true);
                var pos = Transform.GetWorldPosition(target) - new Vector2(sign * 0.7f, 0);
                Transform.SetWorldPosition((user, SEntMan.GetComponent<TransformComponent>(user)), pos);
                var stages = attempt % 2 == 1 ? 2 : 3;
                for (var i = 0; i < stages; i++)
                {
                    SEntMan.GetComponent<MeleeWeaponComponent>(user).NextAttack = TimeSpan.Zero;
                    var input = new SunriseGrabInputEvent(target);
                    SEntMan.EventBus.RaiseLocalEvent(user, ref input);
                }

                Assert.That(HandSys.ThrowHeldItem(user, start.Offset(new Vector2(sign * 6f, 0))));
                Assert.That(SEntMan.HasComponent<ThrownItemComponent>(target));
            });

            await RunTicks((int)Math.Ceiling(1.1 / TickPeriod));
            var expected = Math.Min(100f, attempt * loss);
            await Server.WaitAssertion(() =>
            {
                var stamina = SEntMan.GetComponent<StaminaComponent>(target);
                Assert.That(stamina.StaminaDamage, Is.EqualTo(expected).Within(0.01f));
                Assert.That(stamina.Critical, Is.EqualTo(attempt == throws));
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

        await Server.WaitAssertion(() =>
        {
            SEntMan.System<SharedCombatModeSystem>().SetInCombatMode(user, true);
            for (var i = 0; i < (choke ? 3 : 2); i++)
            {
                SEntMan.GetComponent<MeleeWeaponComponent>(user).NextAttack = TimeSpan.Zero;
                var input = new SunriseGrabInputEvent(target);
                SEntMan.EventBus.RaiseLocalEvent(user, ref input);
            }

            Assert.That(HandSys.ThrowHeldItem(user, start.Offset(new Vector2(6f, 0))));
            var flight = SEntMan.GetComponent<ThrownItemComponent>(target);
            Assert.That((flight.LandTime - flight.ThrownTime)!.Value.TotalSeconds, Is.EqualTo(4d / 7d).Within(0.001));
            Assert.That(SEntMan.GetComponent<PhysicsComponent>(target).LinearVelocity.X, Is.EqualTo(7f).Within(0.05f));
        });

        await RunTicks((int)Math.Ceiling(0.65 / TickPeriod));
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
        });
    }

    [Test]
    public async Task ChokeUsesRespirationCycle()
    {
        await AddAtmosphere();
        var target = ToServer(await SpawnTarget("SunriseCombatUristAverage"));
        var user = await SpawnEntity("SunriseCombatUristHeavy", ToServer(TargetCoords).Offset(new Vector2(0.7f, 0)));
        var breathing = SEntMan.System<RespiratorSystem>();
        // Сначала синхронизируем обоих участников, затем создаём физическую связь.
        await RunTicks(5);
        await Server.WaitAssertion(() =>
        {
            SEntMan.System<SharedCombatModeSystem>().SetInCombatMode(user, true);
            foreach (var stage in Enum.GetValues<SunriseGrabStage>())
            {
                SEntMan.GetComponent<MeleeWeaponComponent>(user).NextAttack = TimeSpan.Zero;
                var input = new SunriseGrabInputEvent(target);
                SEntMan.EventBus.RaiseLocalEvent(user, ref input);
                Assert.That(breathing.IsBreathing(target), Is.EqualTo(stage != SunriseGrabStage.Suffocate));
            }
        });

        await RunTicks((int)Math.Ceiling(2.1 / TickPeriod));
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<RespiratorComponent>(target).SuffocationCycles, Is.GreaterThan(0));
            var damage = SEntMan.System<DamageableSystem>().GetPositiveDamage((target, SEntMan.GetComponent<DamageableComponent>(target)));
            Assert.That(damage.DamageDict.ContainsKey("Asphyxiation"));
            var pulled = SEntMan.GetComponent<PullableComponent>(target);
            Assert.That(SEntMan.System<PullingSystem>().TryStopPull(target, pulled, user));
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
        await Server.WaitAssertion(() =>
        {
            SEntMan.System<SharedCombatModeSystem>().SetInCombatMode(user, true);
            if (shove)
            {
                var melee = SEntMan.GetComponent<MeleeWeaponComponent>(user);
                Assert.That(SEntMan.System<SharedMeleeWeaponSystem>().AttemptDisarmAttack(user, user, melee, target));
                initialDamage = SEntMan.GetComponent<StaminaComponent>(target).StaminaDamage;
                return;
            }

            var input = new SunriseGrabInputEvent(target);
            SEntMan.EventBus.RaiseLocalEvent(user, ref input);
            SEntMan.GetComponent<MeleeWeaponComponent>(user).NextAttack = TimeSpan.Zero;
            SEntMan.EventBus.RaiseLocalEvent(user, ref input);
            Assert.That(HandSys.ThrowHeldItem(user, coords.Offset(new Vector2(3, 0))));
        });

        await RunTicks((int)Math.Ceiling(0.5 / TickPeriod));
        await Server.WaitAssertion(() =>
        {
            var staminaDamage = SEntMan.GetComponent<StaminaComponent>(target).StaminaDamage;
            if (shove)
                Assert.That(staminaDamage, Is.GreaterThan(initialDamage));
            else
                Assert.That(staminaDamage, Is.EqualTo(50f).Within(0.01f));
            var damage = SEntMan.System<DamageableSystem>().GetPositiveDamage((wall, SEntMan.GetComponent<DamageableComponent>(wall)));
            Assert.That(damage.DamageDict.ContainsKey("Structural"));
            Assert.That(SEntMan.HasComponent<KnockedDownComponent>(target));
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
        await Server.WaitAssertion(() =>
        {
            var mode = SEntMan.System<SharedCombatModeSystem>();
            mode.SetInCombatMode(holder, true);
            var input = new SunriseGrabInputEvent(target);
            SEntMan.EventBus.RaiseLocalEvent(holder, ref input);
            SEntMan.GetComponent<MeleeWeaponComponent>(holder).NextAttack = TimeSpan.Zero;
            SEntMan.EventBus.RaiseLocalEvent(holder, ref input);
            Assert.That(SEntMan.GetComponent<SunriseGrabbedComponent>(target).Stage, Is.EqualTo(SunriseGrabStage.Hard));

            if (throwVictim)
            {
                Assert.That(HandSys.ThrowHeldItem(holder, coords.Offset(new Vector2(-2f, 0))));
            }
            else
            {
                mode.SetInCombatMode(rescuer, true);
                var melee = SEntMan.GetComponent<MeleeWeaponComponent>(rescuer);
                Assert.That(SEntMan.System<SharedMeleeWeaponSystem>().AttemptDisarmAttack(rescuer, rescuer, melee, holder));
            }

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
        await Server.WaitAssertion(() =>
        {
            var hands = SEntMan.System<SharedHandsSystem>();
            Assert.That(hands.TryPickupAnyHand(target, item));
            SEntMan.System<SharedCombatModeSystem>().SetInCombatMode(user, true);
            var melee = SEntMan.GetComponent<MeleeWeaponComponent>(user);
            var stamina = SEntMan.GetComponent<StaminaComponent>(target);
            for (var hit = 1; hit <= 4; hit++)
            {
                // Проверяем четыре принятые атаки без восстановления между ними.
                melee.NextAttack = TimeSpan.Zero;
                Assert.That(SEntMan.System<SharedMeleeWeaponSystem>().AttemptDisarmAttack(user, user, melee, target));
                Assert.That(stamina.Critical, Is.EqualTo(hit == 4));
                if (hit < 4)
                {
                    Assert.That(hands.IsHolding(target, item));
                    Assert.That(stamina.StaminaDamage, Is.EqualTo(hit * 25f).Within(0.01f));
                }
            }
        });
    }

    [Test]
    public async Task GrabStagesAndRelease()
    {
        var target = ToServer(await SpawnTarget("SunriseCombatUristAverage"));
        var user = await SpawnEntity("SunriseCombatUristShort", ToServer(TargetCoords));
        var third = await SpawnEntity("SunriseCombatUristTall", ToServer(TargetCoords));
        var cuffs = await SpawnEntity("Handcuffs", ToServer(TargetCoords));
        await Server.WaitAssertion(() =>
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
                Assert.That(input.Handled);
            }

            Assert.That(hands.TryPickupAnyHand(user, cuffs));
            Grab();
            Assert.That(pulled.Puller, Is.Null);
            Assert.That(hands.TryDrop(user, cuffs));
            Grab();
            Grab();
            Assert.That(SEntMan.GetComponent<SunriseGrabbedComponent>(target).Stage, Is.EqualTo(SunriseGrabStage.Soft));
            Assert.That(pull.TryStartPull(third, target), Is.False);
            Assert.That(pull.TryStopPull(target, pulled, target));
            Assert.That(hands.CountFreeHands(user), Is.EqualTo(2));

            foreach (var stage in Enum.GetValues<SunriseGrabStage>())
            {
                melee.NextAttack = TimeSpan.Zero;
                Grab();
                Assert.That(SEntMan.GetComponent<SunriseGrabbedComponent>(target).Stage, Is.EqualTo(stage));
                Assert.That(hands.CountFreeHands(user), Is.EqualTo(stage == SunriseGrabStage.Suffocate ? 0 : 1));
            }

            Assert.That(pull.TryStopPull(target, pulled, user));
            Assert.That(SEntMan.HasComponent<SunriseGrabbedComponent>(target), Is.False);
            Assert.That(hands.CountFreeHands(user), Is.EqualTo(2));
        });
    }
}
