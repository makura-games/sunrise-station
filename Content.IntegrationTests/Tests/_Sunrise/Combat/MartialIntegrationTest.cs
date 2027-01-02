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
using Content.Shared._Sunrise.Combat.MartialArts.Prototypes;
using Content.Shared._Sunrise.Combat.MartialArts.Components;
using Content.Shared.StatusEffectNew;
using Content.Shared._Sunrise.Combat.MartialArts.Events;
using Content.Shared._Sunrise.Flip;
using Content.Shared._Sunrise.SunriseCCVars;
using Content.Shared.Abilities.Mime;
using Content.Shared.Actions.Components;
using Content.Shared.Actions.Events;
using Content.Shared.CombatMode;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.Interaction;
using Content.Shared.Inventory;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Movement.Pulling.Systems;
using Content.Shared.Roles;
using Content.Shared.Stunnable;
using Content.Shared.Throwing;
using Content.Shared.Weapons.Melee;
using Content.Shared.Weapons.Melee.Events;
using Content.Shared.Weapons.Ranged.Events;
using Robust.Client.GameObjects;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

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

    [Test]
    public async Task CapoeiraKickUpUsesTwoEmptyHandSelfDisarms()
    {
        await AddAtmosphere();
        await AddGravity();
        await SetCombatMode(true);
        await Server.WaitPost(() =>
        {
            PrepareFighter(SPlayer);
            Grants.GrantPermanent(SPlayer, "SunriseCapoeira", false);
            SEntMan.System<SharedStunSystem>().TryKnockdown(SPlayer, TimeSpan.FromSeconds(10), force: true);
        });
        await RunTicks(5);
        for (var i = 0; i < 2; i++)
        {
            await Client.WaitPost(() => CEntMan.RaisePredictiveEvent(new DisarmAttackEvent(Player, TargetCoords)));
            await RunTicks(Ticks(1.5));
        }
        await Server.WaitAssertion(() =>
        {
            Assert.That(GetEvents<MartialMoveMatchedEvent>(SPlayer).Single().Move.ID, Is.EqualTo("SunriseCapoeiraKickUp"));
            Assert.That(SEntMan.HasComponent<KnockedDownComponent>(SPlayer), Is.False);
        });
    }

    [Test]
    public async Task NeckSnapRequiresExhaustionBeforeTheHit()
    {
        await AddAtmosphere();
        var target = ToServer(await SpawnTarget("MobHuman"));
        var actions = SEntMan.System<SharedCombatActionSystem>();
        await Server.WaitPost(() =>
        {
            PrepareFighter(SPlayer);
            Grab(SPlayer, target);
            SEntMan.System<SharedGrabSystem>().TryTightenGrab(SPlayer, target, SunriseGrabStage.Suffocate);
            Grants.GrantPermanent(SPlayer, "SunriseCQC", false);
            var snapshot = actions.Capture(SPlayer, target);
            SEntMan.System<SharedStaminaSystem>().TakeStaminaDamage(target, 500);
            var ev = new SunriseCombatResolvedEvent(actions.NextId(), SPlayer, target, SunriseCombatAction.UnarmedHit,
                SPlayer, Snapshot: snapshot, DealtDamage: true);
            SEntMan.EventBus.RaiseLocalEvent(SPlayer, ref ev);
        });
        await Server.WaitAssertion(() =>
        {
            var state = actions.Capture(SPlayer, target);
            Assert.That(state.Stage, Is.EqualTo(SunriseGrabStage.Suffocate));
            Assert.That(state.Target?.Exhausted, Is.True);
            Assert.That(GetEvents<MartialMoveMatchedEvent>(SPlayer), Is.Empty);
        });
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

    private void PerformCombo(EntityUid user, EntityUid target, string sequence, float? speed = null)
    {
        var actions = SEntMan.System<SharedCombatActionSystem>();
        // Захват проводим через систему подтягивания. Остальные шаги подаём после базового действия,
        // чтобы измерять только добавку приёма и не сдвигать цель штатными толчками.
        foreach (var key in sequence)
        {
            Weapon(user).NextAttack = TimeSpan.Zero;
            if (key == 'G')
            {
                Grab(user, target);
                continue;
            }

            var kind = key switch
            {
                'H' => SunriseCombatAction.UnarmedHit,
                'D' => SunriseCombatAction.Disarm,
                'S' => SunriseCombatAction.SelfDisarm,
                'U' => SunriseCombatAction.Hug,
                _ => throw new ArgumentOutOfRangeException(nameof(sequence)),
            };
            var victim = key == 'S' ? user : target;
            var snapshot = actions.Capture(user, victim);
            if (speed is { } velocity)
                snapshot = snapshot with { User = snapshot.User with { Velocity = new Vector2(velocity, 0) } };
            var ev = new SunriseCombatResolvedEvent(actions.NextId(), user, victim, kind, user,
                Snapshot: snapshot, DealtDamage: key == 'H');
            SEntMan.EventBus.RaiseLocalEvent(user, ref ev);
        }
    }

    private int Blunt(EntityUid user)
        => GetEvents<SunriseBeforeMeleeDamageEvent>(user).Last().Damage.DamageDict["Blunt"].Value;

    private sealed class DamageListenerSystem : TestListenerSystem<DamageDealtEvent>;

    [TestPrototypes]
    private const string Styles = """
        - type: sunriseMartialArt
          id: SunriseIntegrationGuard
          rules: SunriseBaseRules
          name: sunrise-martial-test-style
          passives: [SunriseIntegrationBlock, SunriseIntegrationReceived]

        - type: sunriseMartialPassive
          id: SunriseIntegrationBlock
          trigger: [IncomingAttack]
          phase: Before
          cooldown: 5
          effects: [!type:StaminaDamage { damage: 1 }]

        - type: sunriseMartialPassive
          id: SunriseIntegrationReceived
          trigger: [IncomingAttack]
          conditions: [!type:MobStateCondition { mobstate: Alive }]
          cooldown: 5
          effects: [!type:StaminaDamage { damage: 1 }]

        - type: sunriseMartialArt
          id: SunriseIntegrationPair
          rules: SunriseBaseRules
          name: sunrise-martial-test-style
          moves: [SunriseIntegrationLong]

        - type: sunriseMartialMove
          id: SunriseIntegrationLong
          sequence: [Harm, Harm]
          priority: 10
          effects: [!type:StaminaDamage { damage: 1 }]

        - type: sunriseMartialArt
          id: SunriseIntegrationBlocked
          rules: SunriseBaseRules
          name: sunrise-martial-test-style
          moves: [SunriseIntegrationBlockedThrow, SunriseIntegrationBlockedGrab]

        - type: sunriseMartialMove
          id: SunriseIntegrationBlockedThrow
          sequence: [Harm]
          cooldown: 10
          effects: [!type:MartialThrow { distance: 2, speed: 7 }]

        - type: sunriseMartialMove
          id: SunriseIntegrationBlockedGrab
          sequence: [Grab]
          cooldown: 10
          effects:
          - !type:MartialSetGrabStage { stage: Suffocate }
          - !type:StaminaDamage { damage: 5 }

        - type: sunriseMartialArt
          id: SunriseIntegrationGrab
          rules: SunriseBaseRules
          name: sunrise-martial-test-style
          moves: [SunriseIntegrationRaise, SunriseIntegrationRelease, SunriseIntegrationThrow]

        - type: sunriseMartialMove
          id: SunriseIntegrationRaise
          sequence: [{ kind: Grab, maxStage: Soft }]
          userConditions: [!type:MobStateCondition { mobstate: Alive }]
          conditions: [!type:MobStateCondition { mobstate: Alive }]
          effects:
          - !type:MartialSetGrabStage { stage: Hard }
          - !type:StaminaDamage { damage: 5 }

        - type: sunriseMartialMove
          id: SunriseIntegrationRelease
          sequence: [Hug]
          targetPolicy: Held
          effects:
          - !type:MartialReleaseGrab {}
          - !type:ModifyKnockdown { time: 2 }

        - type: sunriseMartialMove
          id: SunriseIntegrationThrow
          sequence: [{ kind: Grab, minStage: Suffocate }]
          effects:
          - !type:MartialThrow { distance: 4, speed: 7 }
        """;

    [TestCase(false)]
    [TestCase(true)]
    public async Task WideSwingUsesNearestTarget(bool reverse)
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
            Grants.GrantPermanent(SPlayer, "SunriseIntegrationPair", false);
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
            foreach (var target in new[] { near, ToServer(far) })
            {
                var cooldowns = Runtime(target).PassiveCooldowns;
                Assert.That(cooldowns.ContainsKey("SunriseIntegrationBlock"), Is.True);
                Assert.That(cooldowns.ContainsKey("SunriseIntegrationReceived"), Is.True);
            }
        });
    }

    [TestCase("damage")]
    [TestCase("finisher")]
    [TestCase("impact")]
    public async Task IndirectEffectsPreserveComboHistory(string effect)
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
        MartialActionContext first = default;
        await Server.WaitPost(() =>
        {
            SEntMan.EnsureComponent<TestListenerComponent>(user);
            Grants.GrantPermanent(user, "SunriseIntegrationPair", false);
            Melee.AttemptLightAttack(user, user, Weapon(user), target);
        });
        await Server.WaitAssertion(() =>
        {
            first = Runtime(user).History.Single();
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
        });
        await RunTicks(Ticks(0.6));
        await Server.WaitPost(() => Melee.AttemptLightAttack(user, user, Weapon(user), target));
        await Server.WaitAssertion(() =>
        {
            Assert.That(GetEvents<MartialInputEvent>(user).Select(e => e.Context.Kind),
                Is.EqualTo(new[] { MartialInput.Harm, MartialInput.Harm }));
            Assert.That(GetEvents<MartialMoveMatchedEvent>(user).Single().Move.ID, Is.EqualTo("SunriseIntegrationLong"));
        });
    }

    private DamageSpecifier Damage(EntityUid uid)
        => SEntMan.System<DamageableSystem>().GetPositiveDamage((uid, SEntMan.GetComponent<DamageableComponent>(uid)));

    [TestCase(false)]
    [TestCase(true)]
    public async Task OrdinaryCombatKeepsBaseStats(bool armed)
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
                Assert.That(SEntMan.HasComponent<MartialRuntimeComponent>(uid), Is.False);
            }
        });
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task GrabEffectsUseRealHolderAndDoNotRepeatInput(bool throwTarget)
    {
        await AddGravity();
        var target = ToServer(await SpawnTarget("MobHuman"));
        var user = await SpawnEntity("MobHuman", ToServer(TargetCoords).Offset(new Vector2(0.5f, 0)));
        await Server.WaitPost(() =>
        {
            PrepareFighter(user);
            Grants.GrantPermanent(user, "SunriseIntegrationGrab", false);
            Grab(user, target);
        });
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<SunriseGrabbedComponent>(target).Stage, Is.EqualTo(SunriseGrabStage.Hard));
            Assert.That(SEntMan.GetComponent<StaminaComponent>(target).StaminaDamage, Is.EqualTo(5f));
            Assert.That(GetEvents<MartialInputEvent>(user).Count(), Is.EqualTo(1));
            Assert.That(GetEvents<MartialMoveMatchedEvent>(user).Single().Move.ID, Is.EqualTo("SunriseIntegrationRaise"));
        });

        await Server.WaitPost(() =>
        {
            if (throwTarget)
            {
                Weapon(user).NextAttack = TimeSpan.Zero;
                Grab(user, target);
                return;
            }

            SEntMan.EventBus.RaiseLocalEvent(target, new InteractHandEvent(user, target));
        });
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.HasComponent<SunriseGrabbedComponent>(target), Is.False);
            Assert.That(SEntMan.HasComponent<ThrownItemComponent>(target), Is.EqualTo(throwTarget));
            if (!throwTarget)
                Assert.That(SEntMan.HasComponent<KnockedDownComponent>(target), Is.True);
        });
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task BlockedGrabEffectPreservesHistoryAndCooldown(bool noFreeHand)
    {
        await AddGravity();
        var target = ToServer(await SpawnTarget("MobHuman"));
        var item = await SpawnEntity("Paper", ToServer(TargetCoords));
        await Server.WaitPost(() =>
        {
            PrepareFighter(SPlayer);
            Grants.GrantPermanent(SPlayer, "SunriseIntegrationBlocked", false);
            if (noFreeHand)
            {
                HandSys.TryPickupAnyHand(SPlayer, item);
                Grab(SPlayer, target);
            }
            else
                Melee.AttemptLightAttack(SPlayer, SPlayer, Weapon(SPlayer), target);
        });
        await Server.WaitAssertion(() =>
        {
            Assert.That(Runtime(SPlayer).History.Single().Kind, Is.EqualTo(noFreeHand ? MartialInput.Grab : MartialInput.Harm));
            Assert.That(Runtime(SPlayer).Cooldowns, Is.Empty);
            Assert.That(SEntMan.HasComponent<ThrownItemComponent>(target), Is.False);
            if (noFreeHand)
            {
                Assert.That(HandSys.IsHolding(SPlayer, item), Is.True);
                Assert.That(SEntMan.GetComponent<SunriseGrabbedComponent>(target).Stage, Is.EqualTo(SunriseGrabStage.Soft));
                Assert.That(SEntMan.GetComponent<StaminaComponent>(target).StaminaDamage, Is.Zero);
            }
        });
    }

    [TestCase("ClothingHandsGlovesBoxingRed")]
    [TestCase("ClothingHandsGlovesCombat")]
    [TestCase("ClothingHandsGlovesNorthStar")]
    [TestCase("ClothingHandsGlovesColorYellow")]
    public async Task JudoEyePokeWorksWithEquippedGloves(string prototype)
    {
        await AddAtmosphere();
        var target = ToServer(await SpawnTarget("MobHuman"));
        var gloves = await SpawnEntity(prototype, ToServer(TargetCoords));
        var equipped = false;
        await Server.WaitPost(() =>
        {
            PrepareFighter(SPlayer);
            Grants.GrantPermanent(SPlayer, "SunriseCorporateJudo", false);
            equipped = SEntMan.System<InventorySystem>().TryEquip(SPlayer, gloves, "gloves", force: true);
            if (!Melee.TryGetWeapon(SPlayer, out var weapon, out var melee))
                return;

            melee.NextAttack = TimeSpan.Zero;
            Melee.AttemptLightAttack(SPlayer, weapon, melee, target);
            melee.NextAttack = TimeSpan.Zero;
            Melee.AttemptDisarmAttack(SPlayer, weapon, melee, target);
            melee.NextAttack = TimeSpan.Zero;
            Melee.AttemptLightAttack(SPlayer, weapon, melee, target);
        });
        await Server.WaitAssertion(() =>
        {
            Assert.That(equipped, Is.True);
            var hit = GetEvents<MartialInputEvent>(SPlayer).First().Context;
            Assert.That(hit.Source, Is.EqualTo(prototype == "ClothingHandsGlovesColorYellow" ? SPlayer : gloves));
            Assert.That(GetEvents<SunriseBeforeMeleeDamageEvent>(SPlayer).First().Unarmed, Is.True);
            Assert.That(hit.Kind, Is.EqualTo(MartialInput.Harm));
            Assert.That(hit.DealtDamage, Is.True);
            Assert.That(GetEvents<MartialMoveMatchedEvent>(SPlayer).Single().Move.ID, Is.EqualTo("SunriseJudoEyePoke"));
            Assert.That(SEntMan.System<StatusEffectsSystem>().TryGetTime(target, "StatusEffectBlindness", out var time), Is.True);
            Assert.That((time.EndEffectTime!.Value - SGameTiming.CurTime).TotalSeconds, Is.EqualTo(15).Within(0.2));
        });
    }

    [TestCase("ClothingHandsGlovesBoxingRed", true)]
    [TestCase("ClothingHandsGlovesCombat", false)]
    [TestCase("ClothingHandsGlovesColorYellow", true)]
    public async Task BoxingGloveFilterAndCooldown(string prototype, bool allowed)
    {
        await AddAtmosphere();
        var target = ToServer(await SpawnTarget("MobHuman"));
        var gloves = await SpawnEntity(prototype, ToServer(TargetCoords));
        await Server.WaitPost(() =>
        {
            PrepareFighter(SPlayer);
            Grants.GrantPermanent(SPlayer, "SunriseBoxing", false);
            SEntMan.System<InventorySystem>().TryEquip(SPlayer, gloves, "gloves", force: true);
            if (!Melee.TryGetWeapon(SPlayer, out var weapon, out var melee))
                return;

            for (var i = 0; i < 3; i++)
            {
                melee.NextAttack = TimeSpan.Zero;
                Melee.AttemptLightAttack(SPlayer, weapon, melee, target);
            }
        });
        await Server.WaitAssertion(() =>
        {
            Assert.That(GetEvents<MartialInputEvent>(SPlayer).Count(), Is.EqualTo(3));
            Assert.That(GetEvents<MartialMoveMatchedEvent>(SPlayer).Count(), Is.EqualTo(allowed ? 1 : 0));
            var runtime = Runtime(SPlayer);
            Assert.That(runtime.History, Is.Empty);
            if (!allowed)
                return;

            var until = runtime.Cooldowns["SunriseBoxingDoubleJab"];
            Assert.That((until - SGameTiming.CurTime).TotalSeconds, Is.EqualTo(3).Within(0.2));
            Assert.That(runtime.Cooldowns["SunriseBoxingBreakaway"], Is.EqualTo(until));
            Assert.That(runtime.Cooldowns["SunriseBoxingBodyShot"], Is.EqualTo(until));
        });
    }

    [Test]
    public async Task JudoThrowUsesShoveAndClearsIndicator()
    {
        await AddAtmosphere();
        var target = ToServer(await SpawnTarget("MobHuman"));
        await SetCombatMode(true);
        await Server.WaitPost(() =>
        {
            PrepareFighter(SPlayer);
            Grants.GrantPermanent(SPlayer, "SunriseCorporateJudo", false);
            Grab(SPlayer, target);
        });
        await RunTicks(5);
        await Client.WaitAssertion(() =>
        {
            var knowledge = CEntMan.GetComponent<MartialKnowledgeComponent>(CEntMan.GetEntity(Player));
            Assert.That(knowledge.ComboSteps, Is.EqualTo(1));
            Assert.That((knowledge.ComboEnds - SGameTiming.CurTime).TotalSeconds, Is.InRange(4d, 5d));
        });
        await Server.WaitPost(() =>
        {
            Weapon(SPlayer).NextAttack = TimeSpan.Zero;
            Melee.AttemptDisarmAttack(SPlayer, SPlayer, Weapon(SPlayer), target);
        });
        await RunTicks(5);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.HasComponent<KnockedDownComponent>(target), Is.True);
            Assert.That(SEntMan.HasComponent<SunriseGrabbedComponent>(target), Is.False);
            Assert.That(Runtime(SPlayer).History, Is.Empty);
        });
        await Client.WaitAssertion(() => Assert.That(
            CEntMan.GetComponent<MartialKnowledgeComponent>(CEntMan.GetEntity(Player)).ComboSteps, Is.Zero));
    }

    [TestCase(null)]
    [TestCase("SunriseBoxing")]
    [TestCase("SunriseCQC")]
    public async Task ChefCqcFollowsKitchenBeaconWithoutConsumingLearnedStyle(string? learned)
    {
        await AddAtmosphere();
        await AddGravity();
        await SetTile(Plating, PlayerCoords, MapData.Grid);
        var target = ToServer(await SpawnTarget("MobHuman"));
        var beacon = await SpawnEntity("DefaultStationBeaconKitchen", ToServer(PlayerCoords));
        await Server.WaitPost(() =>
        {
            PrepareFighter(SPlayer);
            if (learned != null)
                Grants.GrantPermanent(SPlayer, learned, false);
            ProtoId<JobPrototype> chef = "Chef";
            foreach (var special in SProtoMan.Index(chef).Special)
                special.AfterEquip(SPlayer);
            PerformCombo(SPlayer, target, "H");
        });
        await Server.WaitAssertion(() =>
        {
            var knowledge = SEntMan.GetComponent<MartialKnowledgeComponent>(SPlayer);
            Assert.That(knowledge.Active?.Id, Is.EqualTo("SunriseCQC"));
            Assert.That(knowledge.ComboSteps, Is.EqualTo(1));
        });
        await Delete(beacon);
        await Server.WaitPost(() => PerformCombo(SPlayer, target, "H"));
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<MartialKnowledgeComponent>(SPlayer).Active?.Id, Is.EqualTo(learned));
            Assert.That(GetEvents<MartialMoveMatchedEvent>(SPlayer).Count(), Is.EqualTo(learned == "SunriseCQC" ? 1 : 0));
        });
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task GuerillaGlovesExcludeOtherStylesInEitherOrder(bool learnFirst)
    {
        await AddAtmosphere();
        var target = ToServer(await SpawnTarget("MobHuman"));
        var gloves = await SpawnEntity("SunriseClothingHandsGlovesGuerilla", ToServer(TargetCoords));
        await Server.WaitPost(() =>
        {
            PrepareFighter(SPlayer);
            if (learnFirst)
                Grants.GrantPermanent(SPlayer, "SunriseCQC", false);
            SEntMan.System<InventorySystem>().TryEquip(SPlayer, gloves, "gloves", force: true);
            Grab(SPlayer, target);
        });
        await Server.WaitAssertion(() =>
        {
            var knowledge = SEntMan.GetComponent<MartialKnowledgeComponent>(SPlayer);
            Assert.That(knowledge.Active?.Id, Is.EqualTo(learnFirst ? "SunriseCQC" : "SunriseGuerilla"));
            Assert.That(Grants.CanGrant(SPlayer, "SunriseBoxing", false), Is.False);
            var stage = SEntMan.GetComponent<SunriseGrabbedComponent>(target).Stage;
            Assert.That(stage, Is.EqualTo(learnFirst ? SunriseGrabStage.Soft : SunriseGrabStage.Hard));
        });
    }

    [Test]
    public async Task MimeStunnerRechargesOnlyAfterLeavingHand()
    {
        await AddAtmosphere();
        await Server.WaitPost(() => SEntMan.EnsureComponent<MimePowersComponent>(SPlayer));
        await PlaceInHands("SunriseManualMimeStunner");
        await UseInHand();
        await AwaitDoAfters();
        EntityUid gun = default;
        var ammo = new GetAmmoCountEvent();
        var summon = new SunriseMimeStunnerActionEvent { Performer = SPlayer };
        await Server.WaitPost(() =>
        {
            var state = SEntMan.GetComponent<SunriseMimeStunnerUserComponent>(SPlayer);
            var action = state.Action!.Value;
            summon.Action = (action, SEntMan.GetComponent<ActionComponent>(action));
            SEntMan.EventBus.RaiseLocalEvent(SPlayer, summon);
            gun = state.Weapon!.Value;
            SEntMan.EventBus.RaiseLocalEvent(gun, ref ammo);
        });
        await Server.WaitAssertion(() =>
        {
            Assert.That(summon.Handled, Is.True);
            Assert.That(HandSys.IsHolding(SPlayer, gun), Is.True);
            Assert.That(ammo.Count, Is.EqualTo(6));
            Assert.That(summon.Action.Comp.Enabled, Is.False);
            Assert.That(summon.Action.Comp.Cooldown, Is.Null);
        });
        await Server.WaitPost(() => HandSys.TryDrop(SPlayer, gun));
        await RunTicks(2);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.Deleted(gun), Is.True);
            Assert.That(summon.Action.Comp.Enabled, Is.True);
            var cooldown = summon.Action.Comp.Cooldown!.Value;
            Assert.That(cooldown.End - cooldown.Start, Is.EqualTo(TimeSpan.FromSeconds(30)));
        });
    }

    [Test]
    public async Task MimeWallAddsTwoSideSections()
    {
        await AddAtmosphere();
        await AddGravity();
        var origin = ToServer(PlayerCoords);
        for (var x = -1; x <= 1; x++)
        for (var y = -1; y <= 1; y++)
            await SetTile(Plating, SEntMan.GetNetCoordinates(origin.Offset(new Vector2(x, y))), MapData.Grid);
        await Server.WaitPost(() => SEntMan.EnsureComponent<MimePowersComponent>(SPlayer));
        await PlaceInHands("SunriseManualMimeWall");
        await UseInHand();
        await AwaitDoAfters();
        var wall = new InvisibleWallActionEvent { Performer = SPlayer };
        await Server.WaitPost(() => SEntMan.EventBus.RaiseLocalEvent(SPlayer, wall));
        await Server.WaitAssertion(() =>
        {
            Assert.That(wall.Handled, Is.True);
            var query = SEntMan.EntityQueryEnumerator<MetaDataComponent>();
            var count = 0;
            while (query.MoveNext(out var meta))
            {
                if (meta.EntityPrototype?.ID == "WallInvisible")
                    count++;
            }
            Assert.That(count, Is.EqualTo(3));
        });
    }

    [Test]
    public async Task CombinedMimeManualReplacesBareHandStrike()
    {
        await AddAtmosphere();
        await AddGravity();
        var target = ToServer(await SpawnTarget("MobHuman"));
        await Server.WaitPost(() => SEntMan.EnsureComponent<MimePowersComponent>(SPlayer));
        var first = ToServer(await PlaceInHands("SunriseManualMimeStunner"));
        var second = await SpawnEntity("SunriseManualMimeWall", ToServer(TargetCoords));
        await Server.WaitPost(() =>
        {
            var use = new InteractUsingEvent(SPlayer, first, second, ToServer(TargetCoords));
            SEntMan.EventBus.RaiseLocalEvent(second, use);
        });
        await RunTicks(2);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.Deleted(first), Is.True);
            Assert.That(SEntMan.Deleted(second), Is.True);
        });
        await Server.WaitPost(() =>
        {
            var query = SEntMan.EntityQueryEnumerator<SunriseTeachMartialArtComponent>();
            while (query.MoveNext(out var uid, out var manual))
            {
                if (manual.Style.Id == "SunriseMimeElite")
                    HandSys.TryPickupAnyHand(SPlayer, uid);
            }
        });
        await RunTicks(5);
        await UseInHand();
        await AwaitDoAfters();
        await Server.WaitPost(() =>
        {
            PrepareFighter(SPlayer);
            Melee.AttemptLightAttack(SPlayer, SPlayer, Weapon(SPlayer), target);
        });
        await Server.WaitAssertion(() =>
        {
            Assert.That(GetEvents<MartialMoveMatchedEvent>(SPlayer).Single().Move.ID, Is.EqualTo("SunriseMimeChucks"));
            Assert.That(SEntMan.HasComponent<SunriseMimeStunnerUserComponent>(SPlayer), Is.False);
            Assert.That(Melee.GetAttackRate(SPlayer, SPlayer), Is.EqualTo(1.3f).Within(0.01));
            Assert.That(Damage(target).DamageDict["Blunt"].Float(), Is.EqualTo(10));
            Assert.That(SEntMan.System<SharedStaminaSystem>().GetStaminaDamage(target), Is.EqualTo(20));
            Assert.That(SEntMan.HasComponent<ThrownItemComponent>(target), Is.True);
        });
    }

    [TestCase(false, 75)]
    [TestCase(true, 45)]
    [TestCase(true, 100)]
    public async Task CqcKickKnocksOutExhaustedTarget(bool prone, int initialLoss)
    {
        await AddAtmosphere();
        await AddGravity();
        var target = ToServer(await SpawnTarget("MobHuman"));
        await Server.WaitPost(() =>
        {
            PrepareFighter(SPlayer);
            Grants.GrantPermanent(SPlayer, "SunriseCQC", false);
            if (prone)
                SEntMan.System<SharedStunSystem>().TryKnockdown(target, TimeSpan.FromSeconds(10), force: true);
            SEntMan.System<SharedStaminaSystem>().TakeStaminaDamage(target, initialLoss);
            PerformCombo(SPlayer, target, "HH");
        });
        await Server.WaitAssertion(() =>
        {
            Assert.That(GetEvents<MartialMoveMatchedEvent>(SPlayer).Single().Move.ID, Is.EqualTo("SunriseCqcKick"));
            Assert.That(Damage(target).DamageDict["Blunt"].Float(), Is.EqualTo(20));
            Assert.That(SEntMan.HasComponent<ThrownItemComponent>(target), Is.True);
            Assert.That(SEntMan.System<StatusEffectsSystem>().TryGetTime(target, "StatusEffectForcedSleeping", out var time), Is.True);
            Assert.That((time.EndEffectTime!.Value - SGameTiming.CurTime).TotalSeconds, Is.EqualTo(10).Within(0.2));
        });
    }

    [TestCase("SunriseCQC", "GH", true, 0f)]
    [TestCase("SunriseCQC", "H", false, 0f)]
    [TestCase("SunriseCapoeira", "HHD", false, 1.99f)]
    [TestCase("SunriseCapoeira", "GHDH", false, 1.99f)]
    [TestCase("SunriseCapoeira", "GHDH", true, 5f)]
    public async Task ComboRequiresCorrectPostureAndSpeed(string style, string sequence, bool targetDown, float speed)
    {
        await AddAtmosphere();
        await AddGravity();
        var target = ToServer(await SpawnTarget("MobHuman"));
        await Server.WaitPost(() =>
        {
            PrepareFighter(SPlayer);
            Grants.GrantPermanent(SPlayer, style, false);
            if (targetDown)
                SEntMan.System<SharedStunSystem>().TryKnockdown(target, TimeSpan.FromSeconds(10), force: true);
            PerformCombo(SPlayer, target, sequence, speed);
        });
        await Server.WaitAssertion(() =>
        {
            Assert.That(GetEvents<MartialInputEvent>(SPlayer).Count(), Is.EqualTo(sequence.Length));
            Assert.That(GetEvents<MartialMoveMatchedEvent>(SPlayer), Is.Empty);
        });
    }

    [Test]
    public async Task CapoeiraSpinKickReleasesAnotherFightersGrab()
    {
        await AddAtmosphere();
        await AddGravity();
        await SetTile(Plating, PlayerCoords, MapData.Grid);
        var target = ToServer(await SpawnTarget("MobHuman"));
        var holder = await SpawnEntity("MobHuman", ToServer(TargetCoords).Offset(new Vector2(0.6f, 0)));
        var actions = SEntMan.System<SharedCombatActionSystem>();
        await Server.WaitPost(() =>
        {
            PrepareFighter(SPlayer);
            PrepareFighter(holder);
            Grants.GrantPermanent(SPlayer, "SunriseCapoeira", false);
            PerformCombo(SPlayer, target, "GHD");
            SEntMan.System<PullingSystem>().TryStopPull(target, SEntMan.GetComponent<PullableComponent>(target), SPlayer);
            Grab(holder, target);
        });
        await Server.WaitAssertion(() => Assert.That(actions.HeldTarget(holder), Is.EqualTo(target)));
        await Server.WaitPost(() => PerformCombo(SPlayer, target, "H", 2f));
        await Server.WaitAssertion(() =>
        {
            Assert.That(GetEvents<MartialMoveMatchedEvent>(SPlayer).Single().Move.ID, Is.EqualTo("SunriseCapoeiraSpinKick"));
            Assert.That(actions.HeldTarget(holder), Is.Null);
            Assert.That(SEntMan.HasComponent<KnockedDownComponent>(target), Is.True);
        });
    }

    [TestCase("SunriseCorporateJudo", "GD", "SunriseJudoThrow")]
    [TestCase("SunriseCorporateJudo", "DG", "SunriseJudoDiscombobulate")]
    [TestCase("SunriseCorporateJudo", "HDH", "SunriseJudoEyePoke")]
    [TestCase("SunriseCorporateJudo", "DDG", "SunriseJudoWheel")]
    [TestCase("SunrisePTSR", "DG", "SunrisePtsrSweep")]
    [TestCase("SunrisePTSR", "HGD", "SunrisePtsrArmTwist")]
    [TestCase("SunrisePTSR", "HDD", "SunrisePtsrBootKick")]
    [TestCase("SunriseCQC", "GH", "SunriseCqcSlam")]
    [TestCase("SunriseCQC", "HH", "SunriseCqcKick")]
    [TestCase("SunriseCQC", "GG", "SunriseCqcRestrain")]
    [TestCase("SunriseCQC", "DG", "SunriseCqcPressure")]
    [TestCase("SunriseCQC", "DDH", "SunriseCqcConsecutive")]
    [TestCase("SunriseCQC", "H", "SunriseCqcLegSweep")]
    [TestCase("SunriseCQC", "H", "SunriseCqcNeckSnap")]
    [TestCase("SunriseSleepingCarp", "HH", "SunriseCarpGnashingTeeth")]
    [TestCase("SunriseSleepingCarp", "HG", "SunriseCarpKneeHaul")]
    [TestCase("SunriseSleepingCarp", "HD", "SunriseCarpCrashingWaves")]
    [TestCase("SunriseCapoeira", "GHH", "SunriseCapoeiraPushKick")]
    [TestCase("SunriseCapoeira", "DDH", "SunriseCapoeiraCircleKick")]
    [TestCase("SunriseCapoeira", "HHD", "SunriseCapoeiraSweepKick")]
    [TestCase("SunriseCapoeira", "GHDH", "SunriseCapoeiraSpinKick")]
    [TestCase("SunriseCapoeira", "SS", "SunriseCapoeiraKickUp")]
    [TestCase("SunriseKungFuDragon", "DD", "SunriseDragonClaw")]
    [TestCase("SunriseKungFuDragon", "DGH", "SunriseDragonTail")]
    [TestCase("SunriseKungFuDragon", "DHH", "SunriseDragonStrike")]
    [TestCase("SunriseNinjutsu", "HG", "SunriseNinjutsuBiteTheDust")]
    [TestCase("SunriseNinjutsu", "DD", "SunriseNinjutsuDirtyKill")]
    [TestCase("SunriseNinjutsu", "U", "SunriseNinjutsuTakedown")]
    [TestCase("SunriseNinjutsu", "H", "SunriseNinjutsuAssassinate")]
    [TestCase("SunriseNinjutsu", "H", "SunriseNinjutsuSwiftStrike")]
    [TestCase("SunriseKravMaga", "DH", "SunriseKravLegSweep")]
    [TestCase("SunriseKravMaga", "GH", "SunriseKravNeckChop")]
    [TestCase("SunriseKravMaga", "HH", "SunriseKravLungPunch")]
    [TestCase("SunriseBoxing", "HH", "SunriseBoxingDoubleJab")]
    [TestCase("SunriseBoxing", "DH", "SunriseBoxingBodyShot")]
    [TestCase("SunriseBoxing", "HD", "SunriseBoxingBreakaway")]
    public async Task StyleComboAppliesEffects(string style, string sequence, string move)
    {
        await AddAtmosphere();
        await AddGravity();
        var target = ToServer(await SpawnTarget("MobHuman"));
        var userCoords = ToServer(TargetCoords).Offset(new Vector2(0.6f, 0));
        await SetTile(Plating, SEntMan.GetNetCoordinates(userCoords), MapData.Grid);
        var user = await SpawnEntity("MobHuman", userCoords);
        var actions = SEntMan.System<SharedCombatActionSystem>();
        var status = SEntMan.System<StatusEffectsSystem>();
        var stun = SEntMan.System<SharedStunSystem>();
        var stamina = SEntMan.System<SharedStaminaSystem>();
        var item = await SpawnEntity("Crowbar", ToServer(TargetCoords));
        var attackRate = 0f;
        var sprintSpeed = 0f;
        var followUp = new DamageSpecifier { DamageDict = { ["Blunt"] = 4 } };
        await RunTicks(5);
        await Server.WaitPost(() =>
        {
            PrepareFighter(user);
            attackRate = Melee.GetAttackRate(user, user);
            sprintSpeed = Speed(target).CurrentSprintSpeed;
            if (move == "SunriseCqcNeckSnap")
            {
                Grab(user, target);
                SEntMan.System<SharedGrabSystem>().TryTightenGrab(user, target, SunriseGrabStage.Suffocate);
                stamina.TakeStaminaDamage(target, 500);
            }
            if (move == "SunriseCqcLegSweep")
                stun.TryCrawling(user, autoStand: false, drop: false);
            if (move == "SunriseCapoeiraKickUp")
                stun.TryKnockdown(user, TimeSpan.FromSeconds(10), force: true);
            if (move is "SunriseJudoWheel" or "SunrisePtsrBootKick" or "SunriseDragonStrike"
                or "SunriseNinjutsuDirtyKill" or "SunriseNinjutsuSwiftStrike")
                stun.TryKnockdown(target, TimeSpan.FromSeconds(10), force: true);
            if (move == "SunriseCqcPressure")
                HandSys.TryPickupAnyHand(target, item);

            Grants.GrantPermanent(user, style, false);
            if (move is "SunriseNinjutsuSwiftStrike" or "SunriseNinjutsuBiteTheDust")
                SEntMan.EnsureComponent<MartialRuntimeComponent>(user).SurpriseReady = SGameTiming.CurTime + TimeSpan.FromSeconds(5);

            PerformCombo(user, target, sequence, move is "SunriseCapoeiraSweepKick" or "SunriseCapoeiraSpinKick" ? 5f : null);
            if (move == "SunriseCapoeiraPushKick")
            {
                var hit = new SunriseBeforeMeleeDamageEvent(actions.NextId(), user, target, user, false, followUp, true);
                SEntMan.EventBus.RaiseLocalEvent(user, ref hit);
                followUp = hit.Damage;
            }
        });
        await Server.WaitAssertion(() =>
        {
            Assert.That(GetEvents<MartialMoveMatchedEvent>(user).Last().Move.ID, Is.EqualTo(move));
            var loss = stamina.GetStaminaDamage(target);
            var damage = Damage(target).GetTotal().Float();
            var down = SEntMan.HasComponent<KnockedDownComponent>(target);
            switch (move)
            {
                case "SunriseNinjutsuDirtyKill":
                    Assert.That(damage, Is.EqualTo(40).Within(0.1));
                    break;
                case "SunriseJudoWheel":
                    Assert.That(SEntMan.GetComponent<SunriseGrabbedComponent>(target).Stage, Is.EqualTo(SunriseGrabStage.Suffocate));
                    Assert.That(loss, Is.EqualTo(60).Within(0.1));
                    break;
                case "SunriseJudoEyePoke":
                    Assert.That(status.HasStatusEffect(target, "StatusEffectBlindness"), Is.True);
                    break;
                case "SunriseJudoDiscombobulate":
                case "SunriseDragonClaw":
                case "SunriseNinjutsuTakedown":
                    Assert.That(status.HasStatusEffect(target, "SunriseMartialSlow"), Is.True);
                    break;
                case "SunriseBoxingBreakaway":
                    Assert.That(status.HasStatusEffect(target, "SunriseBoxingSlow"), Is.True);
                    break;
                case "SunriseKravLungPunch":
                    Assert.That(status.HasStatusEffect(target, "SunriseMartialBreathless"), Is.True);
                    break;
                case "SunriseKravNeckChop":
                    Assert.That(status.HasStatusEffect(target, "SunriseMartialMuted"), Is.True);
                    Assert.That(actions.HeldTarget(user), Is.EqualTo(target));
                    break;
                case "SunriseCqcSlam":
                    Assert.That(actions.HeldTarget(user), Is.Null);
                    Assert.That(down, Is.True);
                    Assert.That(damage, Is.EqualTo(10));
                    break;
                case "SunriseCqcPressure":
                    Assert.That(loss, Is.EqualTo(65));
                    Assert.That(HandSys.IsHolding(user, item), Is.True);
                    break;
                case "SunriseCqcRestrain":
                    Assert.That(actions.HeldTarget(user), Is.EqualTo(target));
                    Assert.That(actions.Capture(user, target).Stage, Is.EqualTo(SunriseGrabStage.Hard));
                    Assert.That(loss, Is.EqualTo(30));
                    Assert.That(down, Is.True);
                    break;
                case "SunriseCqcLegSweep":
                    Assert.That(down, Is.True);
                    Assert.That(actions.Capture(user, target).User.Down, Is.False);
                    break;
                case "SunriseCapoeiraKickUp":
                    Assert.That(SEntMan.HasComponent<KnockedDownComponent>(user), Is.False);
                    break;
                case "SunriseCqcKick":
                    Assert.That(Damage(target).DamageDict["Blunt"].Float(), Is.EqualTo(20));
                    Assert.That(loss, Is.EqualTo(25));
                    Assert.That(status.HasStatusEffect(target, "StatusEffectForcedSleeping"), Is.False);
                    Assert.That(SEntMan.HasComponent<ThrownItemComponent>(target), Is.True);
                    break;
                case "SunriseCqcConsecutive":
                    Assert.That(loss, Is.EqualTo(70));
                    Assert.That(damage, Is.EqualTo(10));
                    break;
                case "SunriseCapoeiraPushKick":
                    Assert.That(actions.HeldTarget(user), Is.Null);
                    Assert.That(SEntMan.HasComponent<ThrownItemComponent>(target), Is.True);
                    Assert.That(status.HasStatusEffect(target, "SunriseMartialExposed"), Is.True);
                    Assert.That(followUp.DamageDict["Blunt"].Float(), Is.EqualTo(5));
                    Assert.That(down, Is.False);
                    break;
                case "SunriseCapoeiraCircleKick":
                    Assert.That(damage, Is.EqualTo(15));
                    Assert.That(Speed(target).CurrentSprintSpeed, Is.LessThanOrEqualTo(sprintSpeed * 0.5f));
                    break;
                case "SunriseCapoeiraSweepKick":
                case "SunriseCapoeiraSpinKick":
                    Assert.That(down, Is.True);
                    Assert.That(Melee.GetAttackRate(user, user), Is.EqualTo(attackRate * 1.5f).Within(0.01));
                    Assert.That(status.TryGetTime(user, "SunriseMartialHaste", out var haste), Is.True);
                    Assert.That((haste.EndEffectTime!.Value - SGameTiming.CurTime).TotalSeconds, Is.EqualTo(5).Within(0.2));
                    if (move == "SunriseCapoeiraSweepKick")
                    {
                        Assert.That(damage, Is.EqualTo(30));
                        Assert.That(loss, Is.EqualTo(60));
                    }
                    else
                    {
                        Assert.That(damage, Is.EqualTo(75));
                        Assert.That(actions.HeldTarget(user), Is.Null);
                        Assert.That(SEntMan.HasComponent<FlipComponent>(user), Is.True);
                    }
                    break;
                case "SunrisePtsrBootKick":
                case "SunriseCarpCrashingWaves":
                    Assert.That(SEntMan.HasComponent<ThrownItemComponent>(target), Is.True);
                    break;
                case "SunriseCqcNeckSnap":
                case "SunriseCarpGnashingTeeth":
                case "SunriseBoxingDoubleJab":
                case "SunriseNinjutsuAssassinate":
                case "SunriseDragonStrike":
                    Assert.That(damage, Is.Positive);
                    break;
                case "SunrisePtsrArmTwist":
                case "SunriseBoxingBodyShot":
                case "SunriseNinjutsuSwiftStrike":
                    Assert.That(loss, Is.Positive);
                    break;
                default:
                    Assert.That(down, Is.True);
                    break;
            }
        });
    }
}
