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
using Content.Shared._Sunrise.Combat.MartialArts.Conditions;
using Content.Shared._Sunrise.Combat.MartialArts.Events;
using Content.Shared._Sunrise.SunriseCCVars;
using Content.Shared.CombatMode;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.Interaction;
using Content.Shared.Movement.Components;
using Content.Shared.Stunnable;
using Content.Shared.Throwing;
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
          id: SunriseIntegrationWait
          rules: SunriseBaseRules
          name: sunrise-martial-test-style
          moves: [SunriseIntegrationShort, SunriseIntegrationLong]

        - type: sunriseMartialMove
          id: SunriseIntegrationShort
          sequence: [Harm]
          matchMode: WaitForLonger
          waitTime: 3
          effects: [!type:StaminaDamage { damage: 1 }]

        - type: sunriseMartialMove
          id: SunriseIntegrationLong
          sequence: [Harm, Harm]
          priority: 10
          effects: [!type:StaminaDamage { damage: 1 }]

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
            Grants.GrantPermanent(SPlayer, "SunriseIntegrationWait", false);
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
    public async Task IndirectEffectsPreservePendingMove(string effect)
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
}
