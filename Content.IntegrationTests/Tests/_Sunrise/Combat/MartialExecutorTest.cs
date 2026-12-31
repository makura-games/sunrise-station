#nullable enable
using System.Numerics;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.IntegrationTests.Tests.Helpers;
using Content.IntegrationTests.Tests.Interaction;
using Content.Server._Sunrise.Combat.MartialArts.Components;
using Content.Server._Sunrise.Combat.MartialArts.Systems;
using Content.Shared._Sunrise.Combat.MartialArts.Components;
using Content.Shared._Sunrise.Combat.MartialArts.Conditions;
using Content.Shared._Sunrise.Combat.MartialArts.Events;
using Content.Shared._Sunrise.Combat.MartialArts.Prototypes;
using Content.Shared._Sunrise.Combat;
using Content.Shared._Sunrise.SunriseCCVars;
using Content.Shared.CombatMode;
using Content.Shared.Bed.Sleep;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.Interaction.Events;
using Content.Shared.StatusEffectNew;
using Content.Shared.Movement.Components;
using Content.Shared.Standing;
using Content.Shared.Stunnable;
using Content.Shared.Throwing;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._Sunrise.Combat;

public sealed class MartialExecutorTest : InteractionTest
{
    protected override string PlayerPrototype => "MobHuman";

    private sealed class BypassListenerSystem : TestListenerSystem<SunriseGrabProtectionBypassEvent>
    {
        public EntityUid? Allowed;

        protected override void OnDirectedEvent(Entity<TestListenerComponent> ent, ref SunriseGrabProtectionBypassEvent args)
        {
            if (ent.Owner == Allowed && args.User == ent.Owner)
                args.CanBypass = true;
        }
    }

    public MartialExecutorTest()
    {
        PreTestAddOverride(Side.Server, SunriseCCVars.DamagePositiveVariance.Name, 0f);
        PreTestAddOverride(Side.Server, SunriseCCVars.DamageNegativeVariance.Name, 0f);
    }

    internal sealed class DamageListenerSystem : TestListenerSystem<DamageDealtEvent>
    {
        public Action? AfterDamage;

        protected override void OnDirectedEvent(Entity<TestListenerComponent> ent, ref DamageDealtEvent args)
        {
            base.OnDirectedEvent(ent, ref args);
            var callback = AfterDamage;
            AfterDamage = null;
            callback?.Invoke();
        }
    }

    private sealed class DropListenerSystem : TestListenerSystem<DroppedEvent>
    {
        public Action? AfterDrop;

        protected override void OnDirectedEvent(Entity<TestListenerComponent> ent, ref DroppedEvent args)
        {
            base.OnDirectedEvent(ent, ref args);
            var callback = AfterDrop;
            AfterDrop = null;
            callback?.Invoke();
        }
    }

    [TestPrototypes]
    private const string Prototypes = """
        - type: sunriseMartialArt
          id: SunriseExecutorTestArt
          rules: SunriseBaseRules
          name: sunrise-martial-judo
          moves:
          - SunriseExecutorDamage
          - SunriseExecutorRequired
          - SunriseExecutorBudget
          - SunriseExecutorBranch
          - SunriseExecutorPartial
          - SunriseExecutorStatus
          - SunriseExecutorRemoveStatus
          - SunriseExecutorRecovery
          - SunriseExecutorStand
          - SunriseExecutorControl
          - SunriseExecutorTransfer
          - SunriseExecutorThrow
          - SunriseExecutorHeldThrow
          - SunriseExecutorFreeThrow
          - SunriseExecutorReleasedThrow

        - type: sunriseMartialMove
          id: SunriseExecutorDamage
          sequence: [Hug]
          cooldown: 0.01
          staminaCost: 4
          effects:
          - !type:MartialDamage { damageType: Blunt, amount: 5 }
          - !type:MartialStaminaDamage { amount: 7 }

        - type: sunriseMartialMove
          id: SunriseExecutorRequired
          sequence: [Disarm]
          cooldown: 0.01
          staminaCost: 4
          effects:
          - !type:MartialDamage { damageType: Blunt, amount: 5 }
          - !type:MartialTransferItem { subject: User, recipient: Target }

        - type: sunriseMartialMove
          id: SunriseExecutorBudget
          sequence: [Harm]
          cooldown: 0.01
          staminaCost: 60
          effects:
          - !type:MartialDamage { damageType: Blunt, amount: 5 }
          - !type:MartialSpendStamina { subject: User, amount: 60 }

        - type: sunriseMartialEffectSet
          id: SunriseExecutorSet
          effects:
          - !type:MartialDamage { damageType: Blunt, amount: { source: Power, scale: 3 } }
          - !type:MartialAddCounter { subject: User, counter: chain, scope: Pair, amount: 1 }

        - type: sunriseMartialMove
          id: SunriseExecutorBranch
          sequence: [SelfDisarm]
          effects:
          - !type:MartialDropItem { subject: User, required: false }
          - !type:MartialSetFlag { flag: selected }
          - !type:MartialBranch
            flag: selected
            then: [!type:MartialRunSet { set: SunriseExecutorSet }]
            else: [!type:MartialDamage { damageType: Blunt, amount: 90 }]

        - type: sunriseMartialMove
          id: SunriseExecutorPartial
          sequence: [Grab]
          cooldown: 0.01
          staminaCost: 4
          effects:
          - !type:MartialDamage { damageType: Blunt, amount: 5 }
          - !type:MartialAddCounter { subject: User, counter: late, amount: 1 }

        - type: sunriseMartialMove
          id: SunriseExecutorStatus
          sequence: [GrabRepeat]
          effects:
          - !type:MartialApplyStatus { status: StatusEffectForcedSleeping, duration: 10 }

        - type: sunriseMartialMove
          id: SunriseExecutorRemoveStatus
          sequence: [Miss]
          effects:
          - !type:MartialRemoveStatus { status: StatusEffectForcedSleeping }

        - type: sunriseMartialMove
          id: SunriseExecutorRecovery
          sequence: [Harm, Harm]
          effects:
          - !type:MartialRestoreStamina { subject: User, amount: 0.1, fractionOfThreshold: true }
          - !type:MartialSpendStamina { subject: User, amount: 0.05, fractionOfThreshold: true }
          - !type:MartialAddCounter { subject: User, counter: reset, amount: 2 }
          - !type:MartialResetCounter { subject: User, counter: reset }
          - !type:MartialStopSprint {}
          - !type:MartialKnockdown { duration: 2, dropItems: false }

        - type: sunriseMartialMove
          id: SunriseExecutorStand
          sequence: [Disarm, Disarm]
          effects: [!type:MartialStand {}]

        - type: sunriseMartialMove
          id: SunriseExecutorControl
          sequence: [Grab, Grab]
          effects:
          - !type:MartialStun { duration: 3 }
          - !type:MartialParalyze { duration: 2 }
          - !type:MartialSleep { duration: 1 }

        - type: sunriseMartialMove
          id: SunriseExecutorTransfer
          sequence: [Grab, Hug]
          effects: [!type:MartialTransferItem {}]

        - type: sunriseMartialMove
          id: SunriseExecutorThrow
          sequence: [Hug, Hug]
          effects:
          - !type:MartialSetGrabStage { stage: Hard }
          - !type:MartialReleaseGrab {}
          - !type:MartialThrow { distance: 2, speed: 4, requireGrab: false }

        - type: sunriseMartialMove
          id: SunriseExecutorHeldThrow
          sequence: [Hug, Disarm]
          staminaCost: 4
          effects:
          - !type:MartialDamage { damageType: Blunt, amount: 1 }
          - !type:MartialThrow { distance: 2, speed: 4 }

        - type: sunriseMartialEffectSet
          id: SunriseExecutorFreeThrowSet
          effects: [!type:MartialThrow { distance: 2, speed: 4, requireGrab: false }]

        - type: sunriseMartialMove
          id: SunriseExecutorFreeThrow
          sequence: [Hug, Harm]
          staminaCost: 4
          effects:
          - !type:MartialDamage { damageType: Blunt, amount: 1 }
          - !type:MartialBranch
            then: [!type:MartialRunSet { set: SunriseExecutorFreeThrowSet }]

        - type: sunriseMartialMove
          id: SunriseExecutorReleasedThrow
          sequence: [Hug, Grab]
          staminaCost: 4
          effects:
          - !type:MartialReleaseGrab {}
          - !type:MartialRunSet { set: SunriseExecutorFreeThrowSet }
        """;

    [TestCase("SunriseExecutorHeldThrow", true)]
    [TestCase("SunriseExecutorReleasedThrow", true)]
    [TestCase("SunriseExecutorFreeThrow", false)]
    public async Task I04ProtectionAndPersonalBypass(string move, bool held)
    {
        await AddAtmosphere();
        var target = ToServer(await SpawnTarget("MobHuman"));
        var other = await SpawnEntity("MobHuman", ToServer(PlayerCoords));
        var denied = MartialExecutionResult.Completed;
        var allowed = MartialExecutionResult.Rejected;
        var tightened = false;
        var foreign = false;
        var hands = 0;
        DamageSpecifier before = new();
        await Server.WaitPost(() =>
        {
            foreach (var user in new[] { SPlayer, other })
            {
                SEntMan.System<SharedCombatModeSystem>().SetInCombatMode(user, true);
                SEntMan.EnsureComponent<TestListenerComponent>(user);
            }
            if (held)
            {
                var grab = new SunriseGrabInputEvent(target);
                SEntMan.EventBus.RaiseLocalEvent(SPlayer, ref grab);
                SEntMan.System<SharedGrabSystem>().TryTightenGrab(SPlayer, target, SunriseGrabStage.Hard);
            }
            Grant(SPlayer);
            hands = HandSys.CountFreeHands(SPlayer);
            SEntMan.EnsureComponent<SunriseGrabProtectionComponent>(target).PreventsGrab = true;
            before = Damage(target);
            tightened = SEntMan.System<SharedGrabSystem>().TryTightenGrab(SPlayer, target, SunriseGrabStage.Suffocate);
            denied = Execute(move, 100, target);
        });
        await Server.WaitAssertion(() =>
        {
            Assert.That(denied, Is.EqualTo(MartialExecutionResult.Rejected));
            Assert.That(tightened, Is.False);
            Assert.That(HandSys.CountFreeHands(SPlayer), Is.EqualTo(hands));
            Assert.That(StaminaDamage(SPlayer), Is.Zero);
            Assert.That(Damage(target), Is.EqualTo(before));
            Assert.That(SEntMan.HasComponent<ThrownItemComponent>(target), Is.False);
            if (held)
            {
                Assert.That(SEntMan.System<SharedCombatActionSystem>().HeldTarget(SPlayer), Is.EqualTo(target));
                Assert.That(SEntMan.GetComponent<SunriseGrabbedComponent>(target).Stage, Is.EqualTo(SunriseGrabStage.Hard));
            }
        });
        await Server.WaitPost(() =>
        {
            var bypass = SEntMan.System<BypassListenerSystem>();
            bypass.Allowed = SPlayer;
            try
            {
                var grabs = SEntMan.System<SharedGrabSystem>();
                foreign = grabs.TryCombatThrow(other, target, Vector2.UnitX, new(2, 4, RequireGrab: false));
                if (held)
                    tightened = grabs.TryTightenGrab(SPlayer, target, SunriseGrabStage.Suffocate);
                allowed = Execute(move, 101, target);
            }
            finally
            {
                bypass.Allowed = null;
            }
        });
        await Server.WaitAssertion(() =>
        {
            Assert.That(foreign, Is.False);
            Assert.That(tightened, Is.EqualTo(held));
            Assert.That(allowed, Is.EqualTo(MartialExecutionResult.Completed));
            Assert.That(StaminaDamage(SPlayer), Is.EqualTo(4));
            Assert.That(SEntMan.GetComponent<ThrownItemComponent>(target).SunriseCombatImpact, Is.True);
            Assert.That(SEntMan.System<SharedCombatActionSystem>().HeldTarget(SPlayer), Is.Null);
            Assert.That(HandSys.CountFreeHands(SPlayer), Is.EqualTo(2));
        });
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task I04ProtectionGainedDuringExecution(bool held)
    {
        var target = ToServer(await SpawnTarget("MobHuman"));
        MartialExecutionResult result = default;
        await Server.WaitPost(() =>
        {
            SEntMan.System<SharedCombatModeSystem>().SetInCombatMode(SPlayer, true);
            if (held)
            {
                var grab = new SunriseGrabInputEvent(target);
                SEntMan.EventBus.RaiseLocalEvent(SPlayer, ref grab);
                SEntMan.System<SharedGrabSystem>().TryTightenGrab(SPlayer, target, SunriseGrabStage.Hard);
            }
            Grant(SPlayer);
            SEntMan.EnsureComponent<TestListenerComponent>(target);
            SEntMan.System<DamageListenerSystem>().AfterDamage =
                () => SEntMan.EnsureComponent<SunriseGrabProtectionComponent>(target).PreventsGrab = true;
            result = Execute(held ? "SunriseExecutorHeldThrow" : "SunriseExecutorFreeThrow", 100, target);
        });
        await Server.WaitAssertion(() =>
        {
            Assert.That(result, Is.EqualTo(MartialExecutionResult.Partial));
            Assert.That(SEntMan.GetComponent<SunriseGrabProtectionComponent>(target).PreventsGrab, Is.True);
            Assert.That(SEntMan.HasComponent<ThrownItemComponent>(target), Is.False);
            Assert.That(HandSys.CountFreeHands(SPlayer), Is.EqualTo(held ? 1 : 2));
            Assert.That(SEntMan.System<SharedCombatActionSystem>().HeldTarget(SPlayer), Is.EqualTo(held ? target : (EntityUid?) null));
        });
    }

    [Test]
    public async Task RepeatedActionDoesNotRepeatDamageOrCost()
    {
        var target = ToServer(await SpawnTarget("MobHuman"));
        MartialExecutionResult first = default;
        MartialExecutionResult repeated = default;
        float paid = 0;
        DamageSpecifier damage = new();
        float staminaDamage = 0;
        await Server.WaitPost(() =>
        {
            Grant(SPlayer);
            var before = Damage(target);
            first = Execute("SunriseExecutorDamage", 1, target);
            repeated = Execute("SunriseExecutorDamage", 1, target);
            paid = StaminaDamage(SPlayer);
            damage = Damage(target) - before;
            staminaDamage = StaminaDamage(target);
        });
        await Server.WaitAssertion(() =>
        {
            Assert.That(first, Is.EqualTo(MartialExecutionResult.Completed));
            Assert.That(repeated, Is.EqualTo(first));
            Assert.That(paid, Is.EqualTo(4));
            AssertBluntDamage(damage, 5);
            Assert.That(staminaDamage, Is.EqualTo(7));
        });
    }

    [TestCase("SunriseExecutorRequired")]
    [TestCase("SunriseExecutorBudget")]
    public async Task RequiredFailureRejectsWholePlanBeforeDamageAndCost(string move)
    {
        var target = ToServer(await SpawnTarget("MobHuman"));
        MartialExecutionResult result = default;
        float paid = 0;
        DamageSpecifier damage = new();
        await Server.WaitPost(() =>
        {
            Grant(SPlayer);
            var before = Damage(target);
            result = Execute(move, 1, target);
            paid = StaminaDamage(SPlayer);
            damage = Damage(target) - before;
        });
        await Server.WaitAssertion(() =>
        {
            Assert.That(result, Is.EqualTo(MartialExecutionResult.Rejected));
            Assert.That(paid, Is.Zero);
            damage.TrimZeros();
            Assert.That(damage.Empty, Is.True);
        });
    }

    [Test]
    public async Task BranchRunsOneSetAndSkipsUnavailableOptionalEffect()
    {
        var target = ToServer(await SpawnTarget("MobHuman"));
        MartialExecutionResult result = default;
        DamageSpecifier damage = new();
        float counter = 0;
        await Server.WaitPost(() =>
        {
            Grant(SPlayer);
            var before = Damage(target);
            result = Execute("SunriseExecutorBranch", 1, target, power: 2);
            damage = Damage(target) - before;
            counter = SEntMan.System<MartialEvaluationSystem>().GetCounter(SPlayer, "chain", target);
        });
        await Server.WaitAssertion(() =>
        {
            Assert.That(result, Is.EqualTo(MartialExecutionResult.Completed));
            AssertBluntDamage(damage, 6);
            Assert.That(counter, Is.EqualTo(1));
        });
    }

    [Test]
    public async Task LateKnowledgeLossKeepsPartialResultAndNeverRepeatsSuccessfulPart()
    {
        var target = ToServer(await SpawnTarget("MobHuman"));
        MartialExecutionResult first = default;
        MartialExecutionResult repeated = default;
        float paid = 0;
        DamageSpecifier damage = new();
        float counter = 0;
        await Server.WaitPost(() =>
        {
            Grant(SPlayer);
            var before = Damage(target);
            SEntMan.EnsureComponent<TestListenerComponent>(target);
            SEntMan.System<DamageListenerSystem>().AfterDamage =
                () => SEntMan.RemoveComponent<MartialKnowledgeComponent>(SPlayer);
            first = Execute("SunriseExecutorPartial", 1, target);
            Grant(SPlayer);
            repeated = Execute("SunriseExecutorPartial", 1, target);
            paid = StaminaDamage(SPlayer);
            damage = Damage(target) - before;
            counter = SEntMan.System<MartialEvaluationSystem>().GetCounter(SPlayer, "late");
        });
        await Server.WaitAssertion(() =>
        {
            Assert.That(first, Is.EqualTo(MartialExecutionResult.Partial));
            Assert.That(repeated, Is.EqualTo(first));
            Assert.That(paid, Is.EqualTo(4));
            AssertBluntDamage(damage, 5);
            Assert.That(counter, Is.Zero);
        });
    }

    [Test]
    public async Task JudoSlowExpiresAndReleasesTracking()
    {
        var target = ToServer(await SpawnTarget("MobHuman"));
        MartialExecutionResult result = default;
        await Server.WaitPost(() =>
        {
            SEntMan.System<MartialGrantSystem>().GrantPermanent(SPlayer, "SunriseJudo", false);
            result = Execute("SunriseJudoDiscombobulate", 1, target);
        });
        await Server.WaitAssertion(() =>
        {
            Assert.That(result, Is.EqualTo(MartialExecutionResult.Completed));
            var modifiers = SEntMan.GetComponent<MartialModifiersComponent>(target);
            Assert.That(modifiers.Entries, Has.Count.EqualTo(1));
            Assert.That(modifiers.Entries[0].ModifierId.Id, Is.EqualTo("SunriseJudoSlow"));
            Assert.That(modifiers.Stats.MovementSpeed, Is.EqualTo(0.5f));
            Assert.That(SEntMan.GetComponent<MartialExecutionComponent>(SPlayer).Statuses, Is.Empty);
        });
        await RunTicks((int) Math.Ceiling(5 / TickPeriod) + 1);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.HasComponent<MartialModifiersComponent>(target), Is.False);
            Assert.That(SEntMan.HasComponent<MartialModifierTimerComponent>(target), Is.False);
        });
    }

    [Test]
    public async Task StatusCannotBeRemovedByAnotherOwnerAndIsRevokedWithKnowledge()
    {
        var target = ToServer(await SpawnTarget("MobHuman"));
        var other = ToServer(await SpawnTarget("MobHuman"));
        MartialExecutionResult applied = default;
        MartialExecutionResult stolen = default;
        await Server.WaitPost(() =>
        {
            Grant(SPlayer);
            Grant(other);
            applied = Execute("SunriseExecutorStatus", 1, target);
            stolen = Execute("SunriseExecutorRemoveStatus", 2, target, user: other);
        });
        await Server.WaitAssertion(() =>
        {
            Assert.That(applied, Is.EqualTo(MartialExecutionResult.Completed));
            Assert.That(stolen, Is.EqualTo(MartialExecutionResult.Rejected));
            Assert.That(SEntMan.System<StatusEffectsSystem>().HasStatusEffect(target, "StatusEffectForcedSleeping"), Is.True);
        });
        await Server.WaitPost(() => SEntMan.RemoveComponent<MartialKnowledgeComponent>(SPlayer));
        await RunTicks(2);
        await Server.WaitAssertion(() => Assert.That(
            SEntMan.System<StatusEffectsSystem>().HasStatusEffect(target, "StatusEffectForcedSleeping"), Is.False));
    }

    [Test]
    public async Task ComboCompletionAppliesEffectsAndConsumesHistory()
    {
        var target = ToServer(await SpawnTarget("MobHuman"));
        DamageSpecifier damage = new();
        await Server.WaitPost(() =>
        {
            Grant(SPlayer);
            var before = Damage(target);
            var ev = new MartialInputEvent(Context(1, SPlayer, target));
            SEntMan.EventBus.RaiseLocalEvent(SPlayer, ref ev);
            damage = Damage(target) - before;
        });
        await Server.WaitAssertion(() =>
        {
            AssertBluntDamage(damage, 5);
            Assert.That(SEntMan.GetComponent<MartialRuntimeComponent>(SPlayer).History, Is.Empty);
        });
    }

    private void Grant(EntityUid user)
        => SEntMan.System<MartialGrantSystem>().GrantPermanent(user, "SunriseExecutorTestArt", false);

    [Test]
    public async Task RecoveryResetsCounterAndStandPreservesIndependentControl()
    {
        await SetTile(Plating, TargetCoords, MapData.Grid);
        await AddGravity();
        var target = ToServer(await SpawnTarget("MobHuman"));
        MartialExecutionResult recovery = default;
        MartialExecutionResult stand = default;
        MartialExecutionResult control = default;
        MartialExecutionResult blockedStand = default;
        float paid = 0;
        float counter = 0;
        bool stood = false;
        await Server.WaitPost(() =>
        {
            Grant(SPlayer);
            SEntMan.System<SharedStaminaSystem>().TryChangeStaminaResource(SPlayer, 20);
            recovery = Execute("SunriseExecutorRecovery", 1, target);
            paid = StaminaDamage(SPlayer);
            counter = SEntMan.System<MartialEvaluationSystem>().GetCounter(SPlayer, "reset");
            stand = Execute("SunriseExecutorStand", 2, target);
            stood = !SEntMan.System<StandingStateSystem>().IsDown(target);
            control = Execute("SunriseExecutorControl", 3, target);
            blockedStand = Execute("SunriseExecutorStand", 4, target);
        });
        await Server.WaitAssertion(() =>
        {
            Assert.That(recovery, Is.EqualTo(MartialExecutionResult.Completed));
            Assert.That(paid, Is.EqualTo(15).Within(0.01));
            Assert.That(counter, Is.Zero);
            Assert.That(stand, Is.EqualTo(MartialExecutionResult.Completed));
            Assert.That(stood, Is.True);
            Assert.That(SEntMan.GetComponent<InputMoverComponent>(target).Sprinting, Is.False);
            Assert.That(control, Is.EqualTo(MartialExecutionResult.Completed));
            Assert.That(blockedStand, Is.EqualTo(MartialExecutionResult.Rejected));
            Assert.That(SEntMan.HasComponent<StunnedComponent>(target), Is.True);
            Assert.That(SEntMan.System<StandingStateSystem>().IsDown(target), Is.True);
        });
        await RunSeconds(1.5f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.HasComponent<SleepingComponent>(target), Is.False);
            Assert.That(SEntMan.HasComponent<StunnedComponent>(target), Is.True);
        });
    }

    [Test]
    public async Task TransferUsesExistingItemAndRequiresAnAvailableHand()
    {
        var target = ToServer(await SpawnTarget("MobHuman"));
        var item = await SpawnEntity("KitchenKnife", ToServer(TargetCoords));
        MartialExecutionResult result = default;
        bool heldByUser = false;
        bool heldByTarget = true;
        await Server.WaitPost(() =>
        {
            Grant(SPlayer);
            HandSys.TryPickupAnyHand(target, item);
            result = Execute("SunriseExecutorTransfer", 1, target);
            heldByUser = HandSys.IsHolding(SPlayer, item, out _);
            heldByTarget = HandSys.IsHolding(target, item, out _);
        });
        await Server.WaitAssertion(() =>
        {
            Assert.That(result, Is.EqualTo(MartialExecutionResult.Completed));
            Assert.That(heldByUser, Is.True);
            Assert.That(heldByTarget, Is.False);
        });
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task FailedTransferKeepsItemWithOriginalHolder(bool fillDuringDrop)
    {
        var target = ToServer(await SpawnTarget("MobHuman"));
        var coords = ToServer(TargetCoords);
        var item = await SpawnEntity("KitchenKnife", coords);
        var first = await SpawnEntity("Crowbar", coords);
        var second = await SpawnEntity("Crowbar", coords);
        MartialExecutionResult result = default;
        bool heldByUser = true;
        bool heldByTarget = false;
        await Server.WaitPost(() =>
        {
            Grant(SPlayer);
            HandSys.TryPickupAnyHand(target, item);
            HandSys.TryPickupAnyHand(SPlayer, first);
            if (fillDuringDrop)
            {
                SEntMan.EnsureComponent<TestListenerComponent>(item);
                SEntMan.System<DropListenerSystem>().AfterDrop = () => HandSys.TryPickupAnyHand(SPlayer, second);
            }
            else
                HandSys.TryPickupAnyHand(SPlayer, second);

            result = Execute("SunriseExecutorTransfer", 1, target);
            heldByUser = HandSys.IsHolding(SPlayer, item, out _);
            heldByTarget = HandSys.IsHolding(target, item, out _);
        });
        await Server.WaitAssertion(() =>
        {
            Assert.That(result, Is.EqualTo(fillDuringDrop ? MartialExecutionResult.Partial : MartialExecutionResult.Rejected));
            Assert.That(heldByUser, Is.False);
            Assert.That(heldByTarget, Is.True);
            Assert.That(SEntMan.EntityExists(item), Is.True);
        });
    }

    [Test]
    public async Task PlanAccountsForOwnGrabReleaseBeforeThrow()
    {
        var target = ToServer(await SpawnTarget("MobHuman"));
        MartialExecutionResult result = default;
        bool thrown = false;
        EntityUid? held = target;
        await Server.WaitPost(() =>
        {
            Grant(SPlayer);
            SEntMan.System<SharedCombatModeSystem>().SetInCombatMode(SPlayer, true);
            var grab = new SunriseGrabInputEvent(target);
            SEntMan.EventBus.RaiseLocalEvent(SPlayer, ref grab);
            result = Execute("SunriseExecutorThrow", long.MaxValue, target);
            held = SEntMan.System<SharedCombatActionSystem>().HeldTarget(SPlayer);
            thrown = SEntMan.TryGetComponent<ThrownItemComponent>(target, out var throwing) && throwing.SunriseCombatImpact;
        });
        await Server.WaitAssertion(() =>
        {
            Assert.That(result, Is.EqualTo(MartialExecutionResult.Completed));
            Assert.That(held, Is.Null);
            Assert.That(thrown, Is.True);
        });
    }

    private MartialExecutionResult Execute(string move, long action, EntityUid target, float power = 1, EntityUid? user = null)
        => SEntMan.System<MartialExecutorSystem>().TryExecute(SProtoMan.Index<MartialMovePrototype>(move),
            Context(action, user ?? SPlayer, target), power);

    private MartialActionContext Context(long action, EntityUid user, EntityUid target)
        => new(action, SGameTiming.CurTime, user, target, user, MartialInput.Hug, MartialTrigger.Hug,
            default, null, null, null, false, false);

    private static void AssertBluntDamage(DamageSpecifier delta, int amount)
    {
        delta.TrimZeros();
        Assert.That(delta, Is.EqualTo(new DamageSpecifier { DamageDict = { ["Blunt"] = amount } }));
    }

    private DamageSpecifier Damage(EntityUid uid)
        => SEntMan.System<DamageableSystem>().GetPositiveDamage((uid, SEntMan.GetComponent<DamageableComponent>(uid)));

    private float StaminaDamage(EntityUid uid) => SEntMan.System<SharedStaminaSystem>().GetStaminaDamage(uid);
}
