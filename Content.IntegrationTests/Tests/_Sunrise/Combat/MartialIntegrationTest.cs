#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.IntegrationTests.Tests.Helpers;
using Content.IntegrationTests.Tests.Interaction;
using Content.Server._Sunrise.Combat.MartialArts.Components;
using Content.Server._Sunrise.Combat.MartialArts.Systems;
using Content.Shared._Sunrise.Combat;
using Content.Shared._Sunrise.Combat.MartialArts.Components;
using Content.Shared._Sunrise.Combat.MartialArts.Conditions;
using Content.Shared._Sunrise.Combat.MartialArts.Events;
using Content.Shared._Sunrise.Combat.MartialArts.Prototypes;
using Content.Shared._Sunrise.SunriseCCVars;
using Content.Shared.CombatMode;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.Movement.Components;
using Content.Shared.Weapons.Melee;
using Content.Shared.Weapons.Melee.Events;
using Robust.Client.GameObjects;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._Sunrise.Combat;

public sealed class MartialIntegrationTest : InteractionTest
{
    protected override string PlayerPrototype => "MobHuman";

    public MartialIntegrationTest()
    {
        PreTestAddOverride(Side.Server, SunriseCCVars.DamagePositiveVariance.Name, 0f);
        PreTestAddOverride(Side.Server, SunriseCCVars.DamageNegativeVariance.Name, 0f);
        PreTestAddOverride(Side.Server, SunriseCCVars.MoodIncreasesSpeed.Name, false);
        PreTestAddOverride(Side.Server, SunriseCCVars.MoodDecreasesSpeed.Name, false);
    }

    private SharedMeleeWeaponSystem Melee => SEntMan.System<SharedMeleeWeaponSystem>();
    private MartialGrantSystem Grants => SEntMan.System<MartialGrantSystem>();
    private int Ticks(double seconds) => (int) Math.Ceiling(seconds / TickPeriod);
    private MeleeWeaponComponent Weapon(EntityUid uid) => SEntMan.GetComponent<MeleeWeaponComponent>(uid);
    private MovementSpeedModifierComponent Speed(EntityUid uid) => SEntMan.GetComponent<MovementSpeedModifierComponent>(uid);
    private MartialRuntimeComponent Runtime(EntityUid uid) => SEntMan.GetComponent<MartialRuntimeComponent>(uid);

    private void PrepareFighter(EntityUid user)
    {
        SEntMan.EnsureComponent<TestListenerComponent>(user);
        SEntMan.System<SharedCombatModeSystem>().SetInCombatMode(user, true);
    }

    private void Grab(EntityUid user, EntityUid target)
    {
        var grab = new SunriseGrabInputEvent(target);
        SEntMan.EventBus.RaiseLocalEvent(user, ref grab);
    }

    private int Blunt(EntityUid user)
        => GetEvents<SunriseBeforeMeleeDamageEvent>(user).Last().Damage.DamageDict["Blunt"].Value;

    [TestCase(false)]
    [TestCase(true)]
    public async Task I01ManualToDiscombobulate(bool revokeEarly)
    {
        await AddAtmosphere();
        await Server.WaitPost(() => SEntMan.EnsureComponent<TestListenerComponent>(SPlayer));
        var book = ToServer(await PlaceInHands("SunriseManualJudo"));
        await UseInHand();
        await AwaitDoAfters();
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.Deleted(book), Is.True);
            var knowledge = SEntMan.GetComponent<MartialKnowledgeComponent>(SPlayer);
            Assert.That(knowledge.Active?.Id, Is.EqualTo("SunriseJudo"));
            Assert.That(knowledge.Restricted, Is.False);
        });

        // На одной позиции толчок не уносит цель за пределы досягаемости до конца отката.
        var position = ToServer(PlayerCoords);
        var target = await SpawnEntity("MobHuman", position);
        var control = await SpawnEntity("MobHuman", ToServer(TargetCoords));
        var other = await SpawnEntity("MobHuman", ToServer(TargetCoords));
        var cooldown = 0d;
        await Server.WaitPost(() =>
        {
            PrepareFighter(control);
            PrepareFighter(SPlayer);
            Melee.AttemptLightAttack(control, control, Weapon(control), other);
            Melee.AttemptLightAttack(SPlayer, SPlayer, Weapon(SPlayer), target);
            cooldown = (Weapon(SPlayer).NextAttack - SGameTiming.CurTime).TotalSeconds;
        });
        await Server.WaitAssertion(() =>
        {
            var input = GetEvents<MartialInputEvent>(SPlayer).Single().Context;
            Assert.That(input.Kind, Is.EqualTo(MartialInput.Harm));
            Assert.That(GetEvents<SunriseBeforeMeleeDamageEvent>(SPlayer).Single().ActionId, Is.EqualTo(input.ActionId));
            Assert.That(Blunt(SPlayer) - Blunt(control), Is.EqualTo(500));
        });
        await RunTicks(Ticks(cooldown) + 1);
        await Server.WaitPost(() =>
        {
            Melee.AttemptDisarmAttack(control, control, Weapon(control), other);
            Melee.AttemptDisarmAttack(SPlayer, SPlayer, Weapon(SPlayer), target);
            cooldown = (Weapon(SPlayer).NextAttack - SGameTiming.CurTime).TotalSeconds;
        });
        await RunTicks(Ticks(cooldown) + 1);
        await Server.WaitPost(() =>
        {
            Grab(control, other);
            Grab(SPlayer, target);
        });

        void CompareSpeeds(float factor)
        {
            Assert.That(SEntMan.GetComponent<SunriseGrabbedComponent>(target).Stage, Is.EqualTo(SunriseGrabStage.Soft));
            Assert.That(SEntMan.GetComponent<SunriseGrabbedComponent>(other).Stage, Is.EqualTo(SunriseGrabStage.Soft));
            Assert.That(Speed(target).CurrentWalkSpeed, Is.EqualTo(Speed(other).CurrentWalkSpeed * factor).Within(0.001f));
            Assert.That(Speed(target).CurrentSprintSpeed, Is.EqualTo(Speed(other).CurrentSprintSpeed * factor).Within(0.001f));
        }

        await Server.WaitAssertion(() =>
        {
            var inputs = GetEvents<MartialInputEvent>(SPlayer).Select(e => e.Context).ToArray();
            Assert.That(inputs.Select(i => i.Kind), Is.EqualTo(new[] { MartialInput.Harm, MartialInput.Disarm, MartialInput.Grab }));
            Assert.That(inputs.Select(i => i.ActionId), Is.Unique);
            Assert.That(inputs.Select(i => i.Target), Is.All.EqualTo(target));
            var match = GetEvents<MartialMoveMatchedEvent>(SPlayer).Single();
            Assert.That(match.Move.ID, Is.EqualTo("SunriseJudoDiscombobulate"));
            Assert.That(match.Context, Is.EqualTo(inputs[2]));
            var slow = SEntMan.GetComponent<MartialModifiersComponent>(target).Entries.Single();
            Assert.That(slow.ModifierId.Id, Is.EqualTo("SunriseJudoSlow"));
            Assert.That(slow.SourceKey, Is.EqualTo(new MartialSourceKey(Player, MartialAbilityKind.Move, match.Move.ID)));
            Assert.That(slow.ExpiresAt, Is.EqualTo(inputs[2].Time + TimeSpan.FromSeconds(5)));
            CompareSpeeds(0.5f);
        });

        await RunTicks(Ticks(1) + 1);
        if (revokeEarly)
        {
            await Server.WaitPost(() => SEntMan.RemoveComponent<MartialKnowledgeComponent>(SPlayer));
            await Server.WaitAssertion(() =>
            {
                Assert.That(SEntMan.HasComponent<MartialModifiersComponent>(target), Is.False);
                CompareSpeeds(1);
            });
            await Server.WaitPost(() => Melee.AttemptLightAttack(SPlayer, SPlayer, Weapon(SPlayer), target));
            await Server.WaitAssertion(() =>
            {
                Assert.That(GetEvents<SunriseBeforeMeleeDamageEvent>(SPlayer).Count(), Is.EqualTo(2));
                Assert.That(Blunt(SPlayer), Is.EqualTo(Blunt(control)));
            });
        }
        else
            await Server.WaitAssertion(() => CompareSpeeds(0.5f));

        await RunTicks(Ticks(4) + 1);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.HasComponent<MartialModifiersComponent>(target), Is.False);
            Assert.That(GetEvents<MartialMoveMatchedEvent>(SPlayer).Count(), Is.EqualTo(1));
            CompareSpeeds(1);
        });
    }

    [TestPrototypes]
    private const string Styles = """
        - type: sunriseMartialArt
          id: SunriseIntegrationGuard
          rules: SunriseBaseRules
          name: sunrise-martial-judo
          passives: [SunriseIntegrationBlock, SunriseIntegrationReceived]

        - type: sunriseMartialPassive
          id: SunriseIntegrationBlock
          trigger: [IncomingAttack]
          phase: Before
          effects: [!type:MartialAddCounter { subject: User, counter: before, amount: 1 }]

        - type: sunriseMartialPassive
          id: SunriseIntegrationReceived
          trigger: [IncomingAttack]
          conditions: [{ kind: DealtDamage }]
          effects: [!type:MartialAddCounter { subject: User, counter: after, amount: 1 }]

        - type: sunriseMartialArt
          id: SunriseIntegrationWait
          rules: SunriseBaseRules
          name: sunrise-martial-judo
          moves: [SunriseIntegrationShort, SunriseIntegrationLong]

        - type: sunriseMartialMove
          id: SunriseIntegrationShort
          sequence: [Harm]
          matchMode: WaitForLonger
          waitTime: 3
          effects: [!type:MartialSetFlag { flag: short }]

        - type: sunriseMartialMove
          id: SunriseIntegrationLong
          sequence: [Harm, Harm]
          priority: 10
          effects: [!type:MartialSetFlag { flag: long }]

        - type: sunriseMartialArt
          id: SunriseIntegrationBoth
          rules: SunriseBaseRules
          name: sunrise-martial-judo
          moves: [SunriseIntegrationMove]
          passives: [SunriseIntegrationReaction]

        - type: sunriseMartialPassive
          id: SunriseIntegrationReaction
          trigger: [UnarmedHit]
          effects:
          - !type:MartialSpendStamina { subject: User, amount: 3 }
          - !type:MartialDamage { damageType: Blunt, amount: 2 }

        - type: sunriseMartialMove
          id: SunriseIntegrationMove
          sequence: [Harm]
          staminaCost: 4
          effects: [!type:MartialDamage { damageType: Blunt, amount: 3 }]
        """;

    [TestCase(false)]
    [TestCase(true)]
    public async Task I02WideSwingUsesNearestTarget(bool reverse)
    {
        var far = await SpawnTarget("MobHuman");
        var near = await SpawnEntity("MobHuman", ToServer(PlayerCoords).Offset(new Vector2(0, 0.8f)));
        var targets = new List<NetEntity> { far, SEntMan.GetNetEntity(near) };
        if (reverse)
            targets.Reverse();
        await SetCombatMode(true);
        await Server.WaitPost(() =>
        {
            SEntMan.EnsureComponent<TestListenerComponent>(SPlayer);
            Grants.GrantPermanent(SPlayer, "SunriseJudo", false);
            Grants.GrantPermanent(near, "SunriseIntegrationGuard", false);
            Grants.GrantPermanent(ToServer(far), "SunriseIntegrationGuard", false);
        });
        await RunTicks(5);
        await Client.WaitPost(() => CEntMan.RaisePredictiveEvent(new HeavyAttackEvent(Player, targets, TargetCoords)));
        await RunTicks(5);
        await Server.WaitAssertion(() =>
        {
            var input = GetEvents<MartialInputEvent>(SPlayer).Single().Context;
            Assert.That(input.Wide, Is.True);
            Assert.That(input.Target, Is.EqualTo(near));
            var hits = GetEvents<SunriseBeforeMeleeDamageEvent>(SPlayer).ToArray();
            Assert.That(hits.Select(h => h.ActionId), Is.All.EqualTo(input.ActionId));
            var primary = hits.Single(h => h.Primary);
            Assert.That(primary.Target, Is.EqualTo(near));
            Assert.That(primary.Damage.DamageDict["Blunt"].Value - hits.Single(h => !h.Primary).Damage.DamageDict["Blunt"].Value,
                Is.EqualTo(500));
            foreach (var target in new[] { near, ToServer(far) })
            {
                Assert.That(Runtime(target).Counters["before"], Is.EqualTo(1));
                Assert.That(Runtime(target).Counters["after"], Is.EqualTo(1));
            }
        });
    }

    [TestCase("damage")]
    [TestCase("finisher")]
    [TestCase("impact")]
    public async Task I03IndirectEffectsPreservePendingMove(string effect)
    {
        await AddAtmosphere();
        await AddGravity();
        var coords = ToServer(TargetCoords);
        var obstacle = coords.Offset(Vector2.UnitX);
        await SetTile(Plating, SEntMan.GetNetCoordinates(obstacle), MapData.Grid);
        var wall = await SpawnEntity(effect == "finisher" ? "Table" : "WallSolid", obstacle);
        var target = ToServer(await SpawnTarget("SunriseCombatUristAverage"));
        var user = await SpawnEntity("SunriseCombatUristHeavy", coords.Offset(new Vector2(-0.65f, 0)));
        // Сначала доставляем клиенту обе сущности, затем создаём соединение захвата.
        await RunTicks(5);
        await Server.WaitPost(() =>
        {
            SEntMan.System<SharedCombatModeSystem>().SetInCombatMode(user, true);
            Grab(user, target);
        });
        await RunTicks(Ticks(1) + 1);
        PendingMartialMove pending = default;
        MartialActionContext first = default;
        await Server.WaitPost(() =>
        {
            SEntMan.EnsureComponent<TestListenerComponent>(user);
            Grants.GrantPermanent(user, "SunriseIntegrationWait", false);
            Melee.AttemptLightAttack(user, user, Weapon(user), target);
        });
        await Server.WaitAssertion(() =>
        {
            first = Runtime(user).History.Single();
            pending = SEntMan.GetComponent<MartialPendingComponent>(user).Pending;
            Assert.That(pending.Move.Id, Is.EqualTo("SunriseIntegrationShort"));
        });
        await RunTicks(Ticks(1) + 1);
        await Server.WaitPost(() =>
        {
            var grabs = SEntMan.System<SharedGrabSystem>();
            switch (effect)
            {
                case "damage":
                    SEntMan.System<DamageableSystem>().ChangeDamage(target,
                        new DamageSpecifier { DamageDict = { ["Blunt"] = 2 } }, origin: user);
                    break;
                case "finisher":
                    grabs.TryTightenGrab(user, target, SunriseGrabStage.Suffocate);
                    Melee.AttemptLightAttack(user, user, Weapon(user), wall);
                    break;
                case "impact":
                    grabs.TryTightenGrab(user, target, SunriseGrabStage.Hard);
                    HandSys.ThrowHeldItem(user, coords.Offset(new Vector2(3, 0)));
                    break;
            }
        });
        await RunTicks(Ticks(0.5));
        await Server.WaitAssertion(() =>
        {
            if (effect == "finisher")
                Assert.That(GetEvents<SunriseCombatResolvedEvent>(user).Last().Action, Is.EqualTo(SunriseCombatAction.Finisher));
            else
                Assert.That(Damage(target).DamageDict["Blunt"].Value, Is.GreaterThan(Blunt(user)));
            if (effect == "impact")
                Assert.That(Damage(wall).DamageDict.ContainsKey("Structural"), Is.True);
            Assert.That(GetEvents<MartialInputEvent>(user).Count(), Is.EqualTo(1));
            Assert.That(Runtime(user).History, Is.EqualTo(new[] { first }));
            Assert.That(SEntMan.GetComponent<MartialPendingComponent>(user).Pending, Is.EqualTo(pending));
        });
        await RunTicks(Ticks(0.6));
        await Server.WaitPost(() => Melee.AttemptLightAttack(user, user, Weapon(user), target));
        await Server.WaitAssertion(() =>
        {
            Assert.That(GetEvents<MartialInputEvent>(user).Select(e => e.Context.Kind),
                Is.EqualTo(new[] { MartialInput.Harm, MartialInput.Harm }));
            Assert.That(GetEvents<MartialMoveMatchedEvent>(user).Single().Move.ID, Is.EqualTo("SunriseIntegrationLong"));
            Assert.That(SEntMan.HasComponent<MartialPendingComponent>(user), Is.False);
        });
    }

    private DamageSpecifier Damage(EntityUid uid)
        => SEntMan.System<DamageableSystem>().GetPositiveDamage((uid, SEntMan.GetComponent<DamageableComponent>(uid)));

    [TestCase(false)]
    [TestCase(true)]
    public async Task I05OrdinaryCombatKeepsBaseStats(bool armed)
    {
        await AddAtmosphere();
        var target = ToServer(await SpawnTarget("MobHuman"));
        var weapon = armed ? await SpawnEntity("Crowbar", ToServer(TargetCoords)) : SPlayer;
        var walk = 0f;
        var sprint = 0f;
        var rate = 0f;
        var cooldown = TimeSpan.Zero;
        DamageSpecifier expected = new();
        await Server.WaitPost(() =>
        {
            PrepareFighter(SPlayer);
            SEntMan.EnsureComponent<TestListenerComponent>(target);
            if (armed)
                HandSys.TryPickupAnyHand(SPlayer, weapon);
            cooldown = Weapon(weapon).NextAttack - SGameTiming.CurTime;
        });
        if (cooldown > TimeSpan.Zero)
            await RunTicks(Ticks(cooldown.TotalSeconds) + 1);
        await Server.WaitPost(() =>
        {
            walk = Speed(SPlayer).CurrentWalkSpeed;
            sprint = Speed(SPlayer).CurrentSprintSpeed;
            rate = Melee.GetAttackRate(weapon, SPlayer);
            expected = Melee.GetDamage(weapon, SPlayer) * Melee.GetHeavyDamageModifier(weapon, SPlayer);
            Melee.AttemptLightAttack(SPlayer, weapon, Weapon(weapon), target);
            cooldown = Weapon(weapon).NextAttack - SGameTiming.CurTime;
        });
        await Server.WaitAssertion(() =>
        {
            Assert.That(rate, Is.EqualTo(Weapon(weapon).AttackRate));
            Assert.That(cooldown, Is.EqualTo(TimeSpan.FromSeconds(1f / rate)));
            Assert.That(GetEvents<SunriseBeforeMeleeDamageEvent>(SPlayer).Single().Damage, Is.EqualTo(expected));
            Assert.That(GetEvents<DamageDealtEvent>(target).Single(e => e.Origin == SPlayer).Damage, Is.EqualTo(expected));
        });
        await RunTicks(Ticks(cooldown.TotalSeconds) + 1);
        await Server.WaitPost(() => Melee.AttemptLightAttackMiss(SPlayer, weapon, Weapon(weapon), ToServer(TargetCoords)));
        await Server.WaitAssertion(() =>
        {
            Assert.That(GetEvents<MartialInputEvent>(SPlayer).Select(e => e.Context.Kind),
                Is.EqualTo(new[] { armed ? MartialInput.WeaponHit : MartialInput.Harm, MartialInput.Miss }));
            Assert.That(GetEvents<DamageDealtEvent>(target).Count(e => e.Origin == SPlayer), Is.EqualTo(1));
            Assert.That(Speed(SPlayer).CurrentWalkSpeed, Is.EqualTo(walk));
            Assert.That(Speed(SPlayer).CurrentSprintSpeed, Is.EqualTo(sprint));
            foreach (var uid in new[] { SPlayer, target })
            {
                Assert.That(SEntMan.HasComponent<MartialModifiersComponent>(uid), Is.False);
                Assert.That(SEntMan.HasComponent<MartialPassiveComponent>(uid), Is.False);
                Assert.That(SEntMan.HasComponent<MartialExecutionComponent>(uid), Is.False);
            }
        });
    }

    [Test]
    public async Task I06MoveAndReactionShareOneAction()
    {
        var target = ToServer(await SpawnTarget("MobHuman"));
        var nested = MartialExecutionResult.Rejected;
        await Server.WaitPost(() =>
        {
            PrepareFighter(SPlayer);
            Grants.GrantPermanent(SPlayer, "SunriseIntegrationBoth", false);
            SEntMan.EnsureComponent<TestListenerComponent>(target);
            var listener = SEntMan.System<MartialExecutorTest.DamageListenerSystem>();
            // Повторяем приём из обработчика его собственного урона.
            void RepeatMove()
            {
                var match = GetListenerSystem<MartialMoveMatchedEvent>().GetEvents(SPlayer).SingleOrDefault();
                if (match.Move == null)
                {
                    listener.AfterDamage = RepeatMove;
                    return;
                }
                nested = SEntMan.System<MartialExecutorSystem>().TryExecute(match.Move, match.Context);
            }
            listener.AfterDamage = RepeatMove;
            Melee.AttemptLightAttack(SPlayer, SPlayer, Weapon(SPlayer), target);
            var replay = GetListenerSystem<SunriseCombatResolvedEvent>().GetEvents(SPlayer).Single();
            SEntMan.EventBus.RaiseLocalEvent(SPlayer, ref replay);
            listener.AfterDamage = null;
        });
        await Server.WaitAssertion(() =>
        {
            Assert.That(nested, Is.EqualTo(MartialExecutionResult.InProgress));
            var input = GetEvents<MartialInputEvent>(SPlayer).Single().Context;
            Assert.That(GetEvents<MartialMoveMatchedEvent>(SPlayer).Single().Context, Is.EqualTo(input));
            Assert.That(Runtime(SPlayer).History, Is.Empty);
            var results = SEntMan.GetComponent<MartialExecutionComponent>(SPlayer).Results;
            Assert.That(results.Keys.Select(k => k.Ability), Is.EquivalentTo(new[] { "SunriseIntegrationMove", "SunriseIntegrationReaction" }));
            Assert.That(results.Keys.Select(k => k.ActionId), Is.All.EqualTo(input.ActionId));
            Assert.That(results.Values, Is.All.EqualTo(MartialExecutionResult.Completed));
            Assert.That(SEntMan.System<SharedStaminaSystem>().GetStaminaDamage(SPlayer), Is.EqualTo(7));
            Assert.That(GetEvents<DamageDealtEvent>(target).Select(e => e.Damage.DamageDict["Blunt"].Value),
                Is.EqualTo(new[] { Blunt(SPlayer), 200, 300 }));
        });
    }
}
