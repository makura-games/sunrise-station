#nullable enable
using System.Collections.Frozen;
using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.IntegrationTests.Tests.Helpers;
using Content.IntegrationTests.Tests.Interaction;
using Content.Server._Sunrise.Combat.MartialArts.Components;
using Content.Server._Sunrise.Combat.MartialArts.Systems;
using Content.Shared._Sunrise.Combat;
using Content.Shared._Sunrise.Combat.MartialArts.Components;
using Content.Shared._Sunrise.Combat.MartialArts.Conditions;
using Content.Shared._Sunrise.Combat.MartialArts.Effects;
using Content.Shared._Sunrise.Combat.MartialArts.Events;
using Content.Shared._Sunrise.Combat.MartialArts.Modifiers;
using Content.Shared._Sunrise.Combat.MartialArts.Prototypes;
using Content.Shared._Sunrise.Combat.MartialArts.Systems;
using Content.Shared._Sunrise.SunriseCCVars;
using Content.Shared.CombatMode;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Systems;
using Content.Shared.Weapons.Melee;
using Robust.Shared.GameObjects;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.Manager;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests._Sunrise.Combat;

public sealed class MartialModifierTest : InteractionTest
{
    protected override string PlayerPrototype => "MobHuman";

    public MartialModifierTest()
    {
        PreTestAddOverride(Side.Server, SunriseCCVars.DamagePositiveVariance.Name, 0f);
        PreTestAddOverride(Side.Server, SunriseCCVars.DamageNegativeVariance.Name, 0f);
        // Настроение меняет скорость бега на сервере независимо от проверяемого таймера.
        PreTestAddOverride(Side.Server, SunriseCCVars.MoodIncreasesSpeed.Name, false);
        PreTestAddOverride(Side.Server, SunriseCCVars.MoodDecreasesSpeed.Name, false);
    }

    [TestPrototypes]
    private const string Prototypes = """
        - type: sunriseMartialModifier
          id: SunriseTestRate
          stat: AttackRate
          operation: Multiply
          duration: 5
          value: 1

        - type: sunriseMartialModifier
          id: SunriseTestRateAdd
          stat: AttackRate
          operation: Add
          duration: 5
          value: 1

        - type: sunriseMartialModifier
          id: SunriseTestExtraRate
          stat: ExtraAttackRate
          operation: Add
          duration: 5
          value: 1

        - type: sunriseMartialModifier
          id: SunriseTestExtraDamage
          stat: ExtraDamage
          operation: Add
          duration: 5
          value: 1

        - type: sunriseMartialModifier
          id: SunriseTestDamage
          stat: Damage
          operation: Multiply
          duration: 5
          value: 1

        - type: sunriseMartialModifier
          id: SunriseTestIncoming
          stat: IncomingDamage
          operation: Multiply
          duration: 5
          value: 1

        - type: sunriseMartialModifier
          parent: SunriseJudoSlow
          id: SunriseTestIndependent
          stacking: Independent

        - type: sunriseMartialModifier
          parent: SunriseTestExtraDamage
          id: SunriseTestSum
          stacking: Stack
          maxStacks: 2
          value: { source: Stacks, offset: 1 }

        - type: sunriseMartialModifier
          parent: SunriseTestDamage
          id: SunriseTestProduct
          stacking: Stack
          maxStacks: 2

        - type: sunriseMartialRules
          parent: SunriseBaseRules
          id: SunriseTestNarrowRules
          limits:
            MovementSpeed: { min: 0.4, max: 1.1 }

        - type: sunriseMartialArt
          id: SunriseTestModifierStyle
          name: sunrise-martial-judo
          rules: SunriseTestNarrowRules
          moves: [SunriseJudoDiscombobulate, SunriseJudoThrow]
          passives: [SunriseTestTimerless]

        - type: sunriseMartialPassive
          id: SunriseTestTimerless
          mode: State
          fullOnly: true
          modifiers: [SunriseTestTimerlessRate]

        - type: sunriseMartialModifier
          parent: SunriseTestRate
          id: SunriseTestTimerlessRate
          value: 2
        """;

    private const string MoveId = "SunriseJudoDiscombobulate";
    private const string Judo = "SunriseJudo";
    private MartialModifierSystem Modifiers => SEntMan.System<MartialModifierSystem>();
    private MartialModifiersComponent Current => SEntMan.GetComponent<MartialModifiersComponent>(SPlayer);
    private int Ticks(double seconds) => (int) Math.Ceiling(seconds / TickPeriod);

    private void Grant(EntityUid uid, string style = Judo)
        => SEntMan.System<MartialGrantSystem>().GrantPermanent(uid, style, false);

    private void Apply(string modifier, float amount, string style = Judo)
    {
        var key = new MartialSourceKey(Player, MartialAbilityKind.Move, MoveId);
        if (!Modifiers.TryApply(SPlayer, key, style, modifier, amount))
            throw new InvalidOperationException(modifier);
    }

    [Test]
    public async Task M01LimitsAndNeutral()
    {
        var results = new List<MartialStats>();
        await Server.WaitPost(() =>
        {
            Grant(SPlayer);
            foreach (var input in new[] { -30f, -20f, -4f, 0f, 0.2f, 0.5f, 1f, 1.25f, 1.5f, 3f, 4f, 20f, 30f })
            {
                Apply("SunriseTestExtraRate", input);
                Apply("SunriseTestRate", input);
                Apply("SunriseTestExtraDamage", input);
                Apply("SunriseTestDamage", input);
                Apply("SunriseJudoSlow", input);
                results.Add(Current.Stats);
            }
            Apply("SunriseTestExtraRate", 0);
            Apply("SunriseTestExtraDamage", 0);
            Apply("SunriseTestRate", 1);
            Apply("SunriseTestDamage", 1);
            Apply("SunriseJudoSlow", 1);
        });
        await Server.WaitAssertion(() =>
        {
            Assert.That(Current.Stats, Is.EqualTo(MartialStats.Neutral));
            Assert.That(results.Select(x => x.AttackRate), Is.EqualTo(new[] { .5f, .5f, .5f, .5f, .5f, .5f, 1, 1.25f, 1.5f, 3, 4, 4, 4 }));
            Assert.That(results.Select(x => x.Damage), Is.EqualTo(new[] { .5f, .5f, .5f, .5f, .5f, .5f, 1, 1.25f, 1.5f, 3, 3, 3, 3 }));
            Assert.That(results.Select(x => x.MovementSpeed), Is.EqualTo(new[] { .2f, .2f, .2f, .2f, .2f, .5f, 1, 1.25f, 1.5f, 1.5f, 1.5f, 1.5f, 1.5f }));
            Assert.That(results.Select(x => x.ExtraDamage), Is.EqualTo(new[] { -20f, -20, -4, 0, .2f, .5f, 1, 1.25f, 1.5f, 3, 4, 20, 20 }));
            Assert.That(results.Select(x => x.ExtraAttackRate), Is.EqualTo(new[] { -4f, -4, -4, 0, .2f, .5f, 1, 1.25f, 1.5f, 3, 4, 4, 4 }));
        });
    }

    [Test]
    public async Task M02OrderAndPacket()
    {
        var rates = new List<float>();
        var packets = new List<DamageSpecifier>();
        var weapon = await SpawnEntity("Crowbar", ToServer(TargetCoords));
        await Server.WaitPost(() =>
        {
            var melee = SEntMan.System<SharedMeleeWeaponSystem>();
            var component = SEntMan.GetComponent<MeleeWeaponComponent>(weapon);
            component.AttackRate = 2;
            component.Damage = new DamageSpecifier { DamageDict = { ["Blunt"] = 4, ["Slash"] = 6, ["Heat"] = -2 } };
            var effects = new (string Id, float Amount)[]
            {
                ("SunriseTestRateAdd", .25f), ("SunriseTestRate", 1.6f), ("SunriseTestExtraRate", 1),
                ("SunriseTestExtraDamage", 3), ("SunriseTestDamage", 2),
            };
            for (var i = 0; i < 2; i++)
            {
                Grant(SPlayer);
                foreach (var (id, amount) in effects)
                    Apply(id, amount);
                rates.Add(melee.GetAttackRate(weapon, SPlayer));
                melee.GetResistanceBypass(weapon, SPlayer);
                packets.Add(melee.GetDamage(weapon, SPlayer));
                if (i == 0)
                    SEntMan.RemoveComponent<MartialKnowledgeComponent>(SPlayer);
                Array.Reverse(effects);
            }
            packets.Add(Modifiers.OutgoingDamage(SPlayer, new DamageSpecifier()));
            Apply("SunriseTestExtraRate", -4);
            Apply("SunriseTestExtraDamage", -20);
            rates.Add(melee.GetAttackRate(weapon, SPlayer));
            packets.Add(melee.GetDamage(weapon, SPlayer));
        });
        await Server.WaitAssertion(() =>
        {
            Assert.That(rates, Is.EqualTo(new[] { 6f, 6f, .01f }));
            foreach (var packet in packets.Take(2))
            {
                Assert.That(packet.DamageDict["Blunt"].Value, Is.EqualTo(1040));
                Assert.That(packet.DamageDict["Slash"].Value, Is.EqualTo(1560));
                Assert.That(packet.DamageDict["Heat"].Value, Is.EqualTo(-200));
            }
            Assert.That(packets[2].DamageDict, Is.Empty);
            Assert.That(packets[3].AnyPositive(), Is.False);
            Assert.That(packets[3].DamageDict["Heat"].Value, Is.EqualTo(-200));
            Assert.That(Current.Entries, Has.Count.EqualTo(5));
        });
    }

    [Test]
    public async Task M03RefreshAndIndependent()
    {
        var start = TimeSpan.Zero;
        var end = TimeSpan.Zero;
        await Server.WaitPost(() =>
        {
            Grant(SPlayer);
            start = SGameTiming.CurTime;
            Apply("SunriseJudoSlow", .5f);
            Apply("SunriseTestIndependent", .8f);
        });
        await RunTicks(Ticks(2));
        await Server.WaitPost(() =>
        {
            end = SGameTiming.CurTime + TimeSpan.FromSeconds(5);
            Apply("SunriseJudoSlow", .75f);
            Apply("SunriseTestIndependent", .9f);
        });
        await Server.WaitAssertion(() =>
        {
            Assert.That(Current.Entries, Has.Count.EqualTo(3));
            Assert.That(Current.NextExpiry, Is.EqualTo(start + TimeSpan.FromSeconds(5)));
            var refreshed = Current.Entries.Single(e => e.ModifierId.Id == "SunriseJudoSlow");
            Assert.That(refreshed.Amount, Is.EqualTo(.75f));
            Assert.That(refreshed.ExpiresAt, Is.EqualTo(end));
            Assert.That(Current.Entries.All(e => e.Stacks == 1), Is.True);
        });
        await RunTicks(Ticks(3) + 1);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Current.Entries, Has.Count.EqualTo(2));
            Assert.That(Current.NextExpiry, Is.EqualTo(end));
            Assert.That(Current.Stats.MovementSpeed, Is.EqualTo(.675f).Within(.0001f));
        });
        await RunTicks(Ticks(2));
        await AssertExpired();
    }

    [Test]
    public async Task M04CappedStacksRenewTogether()
    {
        for (var i = 1; i <= 3; i++)
        {
            if (i > 1)
                await RunTicks(Ticks(1));
            var end = TimeSpan.Zero;
            await Server.WaitPost(() =>
            {
                if (i == 1)
                    Grant(SPlayer);
                Apply("SunriseTestSum", i);
                Apply("SunriseTestProduct", 1 + .1f * i);
                end = SGameTiming.CurTime + TimeSpan.FromSeconds(5);
            });
            await Server.WaitAssertion(() =>
            {
                var count = Math.Min(2, i);
                Assert.That(Current.Entries, Has.Count.EqualTo(2));
                Assert.That(Current.Entries.All(e => e.Stacks == count && e.ExpiresAt == end), Is.True);
                Assert.That(Current.Stats.ExtraDamage, Is.EqualTo(count * i));
                Assert.That(Current.Stats.Damage, Is.EqualTo(MathF.Pow(1 + .1f * i, count)).Within(.0001f));
            });
        }
        await RunTicks(Ticks(5) + 1);
        await AssertExpired();
    }

    private async Task AssertExpired()
    {
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.HasComponent<MartialModifiersComponent>(SPlayer), Is.False);
            Assert.That(SEntMan.HasComponent<MartialModifierTimerComponent>(SPlayer), Is.False);
            Assert.That(Modifiers.TargetCount(SPlayer, Judo), Is.Zero);
        });
    }

    private MartialExecutionResult Execute(EntityUid user, EntityUid target, long id, MartialMovePrototype? move = null)
    {
        var input = new MartialActionContext(id, SGameTiming.CurTime, user, target, user, MartialInput.Grab,
            MartialTrigger.Grab, default, null, null, null, false, false);
        return SEntMan.System<MartialExecutorSystem>().TryExecute(move ?? SProtoMan.Index<MartialMovePrototype>(MoveId), input);
    }

    [Test]
    public async Task M05SeparateOwners()
    {
        var target = ToServer(await SpawnTarget("MobHuman"));
        var other = await SpawnEntity("MobHuman", ToServer(TargetCoords));
        var speeds = new List<float>();
        var owners = new List<int>();
        await Server.WaitPost(() =>
        {
            var movement = SEntMan.GetComponent<MovementSpeedModifierComponent>(target);
            var baseline = movement.CurrentWalkSpeed;
            Grant(SPlayer);
            Grant(other);
            Execute(SPlayer, target, 1);
            Execute(other, target, 1);
            speeds.Add(movement.CurrentWalkSpeed / baseline);
            owners.Add(Modifiers.TargetCount(SPlayer, Judo));
            SEntMan.RemoveComponent<MartialKnowledgeComponent>(SPlayer);
            speeds.Add(movement.CurrentWalkSpeed / baseline);
            owners.Add(Modifiers.TargetCount(SPlayer, Judo));
            owners.Add(Modifiers.TargetCount(other, Judo));
            SEntMan.RemoveComponent<MartialKnowledgeComponent>(other);
            speeds.Add(movement.CurrentWalkSpeed / baseline);
            owners.Add(Modifiers.TargetCount(other, Judo));
        });
        await Server.WaitAssertion(() =>
        {
            Assert.That(speeds, Is.EqualTo(new[] { .25f, .5f, 1f }));
            Assert.That(owners, Is.EqualTo(new[] { 1, 0, 1, 0 }));
            Assert.That(SEntMan.HasComponent<MartialModifiersComponent>(target), Is.False);
        });
    }

    [Test]
    public async Task M05NarrowLimitsAndCleanup()
    {
        const string style = "SunriseTestModifierStyle";
        var target = ToServer(await SpawnTarget("MobHuman"));
        var other = await SpawnEntity("MobHuman", ToServer(TargetCoords));
        await Server.WaitPost(() =>
        {
            Grant(SPlayer);
            Grant(other, style);
            Execute(SPlayer, target, 1);
            Execute(other, target, 1);
            var source = new MartialSourceKey(SEntMan.GetNetEntity(other), MartialAbilityKind.Move, "SunriseJudoThrow");
            Modifiers.TryApply(target, source, style, "SunriseTestDamage", 1.5f);
        });
        await Server.WaitAssertion(() =>
        {
            var comp = SEntMan.GetComponent<MartialModifiersComponent>(target);
            Assert.That(comp.Stats.MovementSpeed, Is.EqualTo(.4f));
            Assert.That(comp.Entries, Has.Count.EqualTo(3));
        });
        await Server.WaitPost(() => SEntMan.System<MartialGrantSystem>().GrantPermanent(other, style, true));
        await Server.WaitAssertion(() =>
        {
            var comp = SEntMan.GetComponent<MartialModifiersComponent>(target);
            Assert.That(comp.Entries, Has.Count.EqualTo(2));
            Assert.That(comp.Stats.MovementSpeed, Is.EqualTo(.5f));
            Assert.That(comp.Stats.Damage, Is.EqualTo(1.5f));
        });
        await Server.WaitPost(() => SEntMan.System<MobStateSystem>().ChangeMobState(target, MobState.Dead));
        await Server.WaitAssertion(() =>
        {
            Assert.That(Modifiers.TargetCount(SPlayer, Judo), Is.Zero);
            Assert.That(Modifiers.TargetCount(other, style), Is.Zero);
            Assert.That(SEntMan.HasComponent<MartialModifiersComponent>(target), Is.False);
        });
        await Server.WaitPost(() =>
        {
            Execute(SPlayer, other, 2);
            SEntMan.DeleteEntity(other);
        });
        await Server.WaitAssertion(() => Assert.That(Modifiers.TargetCount(SPlayer, Judo), Is.Zero));
    }

    [Test]
    public async Task M06PauseShiftsOnlyTimedEntries()
    {
        const string style = "SunriseTestModifierStyle";
        var target = ToServer(await SpawnTarget("MobHuman"));
        var remaining = TimeSpan.Zero;
        await Server.WaitPost(() =>
        {
            Grant(SPlayer, style);
            Execute(SPlayer, target, 1);
        });
        await RunTicks(Ticks(2));
        await Server.WaitPost(() =>
        {
            remaining = SEntMan.GetComponent<MartialModifiersComponent>(target).NextExpiry!.Value - SGameTiming.CurTime;
            SEntMan.System<MetaDataSystem>().SetEntityPaused(target, true);
        });
        await RunTicks(Ticks(4));
        await Server.WaitPost(() => SEntMan.System<MetaDataSystem>().SetEntityPaused(target, false));
        await Server.WaitAssertion(() =>
        {
            var timed = SEntMan.GetComponent<MartialModifiersComponent>(target);
            Assert.That(remaining.TotalSeconds, Is.EqualTo(3).Within(2 * TickPeriod));
            Assert.That(timed.NextExpiry - SGameTiming.CurTime, Is.EqualTo(remaining));
            Assert.That(timed.Entries.Single().ExpiresAt, Is.EqualTo(timed.NextExpiry));
            Assert.That(Current.NextExpiry, Is.Null);
            Assert.That(Current.Entries.Single().ExpiresAt, Is.Null);
            Assert.That(SEntMan.HasComponent<MartialModifierTimerComponent>(SPlayer), Is.False);
        });
        await RunTicks(Ticks(remaining.TotalSeconds) + 1);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.HasComponent<MartialModifiersComponent>(target), Is.False);
            Assert.That(Current.Stats.AttackRate, Is.EqualTo(2));
            Assert.That(Modifiers.TargetCount(SPlayer, style), Is.EqualTo(1));
        });
    }

    [Test]
    public async Task M07IncomingPacket()
    {
        var original = new DamageSpecifier { DamageDict = { ["Blunt"] = 10 } };
        var received = new List<int>();
        await Server.WaitPost(() =>
        {
            SEntMan.EnsureComponent<TestListenerComponent>(SPlayer);
            Grant(SPlayer);
            var damage = SEntMan.System<DamageableSystem>();
            foreach (var factor in new[] { .5f, 1.5f })
            {
                Apply("SunriseTestIncoming", factor);
                damage.TryChangeDamage(SPlayer, original, out var delta);
                received.Add(delta.GetTotal().Value);
            }
        });
        await Server.WaitAssertion(() =>
        {
            Assert.That(received, Is.EqualTo(new[] { 500, 1500 }));
            Assert.That(original.GetTotal().Value, Is.EqualTo(1000));
            Assert.That(GetEvents<DamageDealtEvent>(SPlayer).Count(), Is.EqualTo(2));
            Assert.That(GetEvents<MartialInputEvent>(SPlayer), Is.Empty);
        });
    }

    [Test]
    public async Task M08AttackTempoAndGrabBoundary()
    {
        var target = ToServer(await SpawnTarget("MobHuman"));
        var delays = new List<double>();
        var stages = new List<SunriseGrabStage>();
        var rate = 0f;
        void Grab()
        {
            var input = new SunriseGrabInputEvent(target);
            SEntMan.EventBus.RaiseLocalEvent(SPlayer, ref input);
            stages.Add(SEntMan.GetComponent<SunriseGrabbedComponent>(target).Stage);
        }

        await Server.WaitPost(() =>
        {
            Grant(SPlayer);
            SEntMan.System<SharedCombatModeSystem>().SetInCombatMode(SPlayer, true);
            var melee = SEntMan.System<SharedMeleeWeaponSystem>();
            var weapon = SEntMan.GetComponent<MeleeWeaponComponent>(SPlayer);
            rate = melee.GetAttackRate(SPlayer, SPlayer);
            void Hit()
            {
                weapon.NextAttack = SGameTiming.CurTime;
                melee.AttemptLightAttack(SPlayer, SPlayer, weapon, target);
                delays.Add((weapon.NextAttack - SGameTiming.CurTime).TotalSeconds);
            }

            Hit();
            Apply("SunriseTestRate", 4);
            Apply("SunriseTestExtraRate", 4);
            Hit();
            weapon.NextAttack = SGameTiming.CurTime;
            Grab();
            delays.Add((weapon.NextAttack - SGameTiming.CurTime).TotalSeconds);
        });
        await RunTicks(Ticks(1) - 1);
        await Server.WaitPost(Grab);
        await RunTicks(1);
        await Server.WaitPost(Grab);
        await Server.WaitAssertion(() =>
        {
            Assert.That(delays[0], Is.EqualTo(1 / rate).Within(1e-6));
            Assert.That(delays[1], Is.EqualTo(1 / ((rate + 4) * 4)).Within(1e-6));
            Assert.That(delays[2], Is.EqualTo(1));
            Assert.That(stages, Is.EqualTo(new[] { SunriseGrabStage.Soft, SunriseGrabStage.Soft, SunriseGrabStage.Hard }));
        });
    }

    private static (float Rate, float Walk, float Sprint) ReadStats(IEntityManager entities, EntityUid uid)
    {
        var speed = entities.GetComponent<MovementSpeedModifierComponent>(uid);
        return (entities.System<SharedMeleeWeaponSystem>().GetAttackRate(uid, uid),
            speed.CurrentWalkSpeed, speed.CurrentSprintSpeed);
    }

    [Test]
    public async Task M09PredictionAndRollback()
    {
        await AddAtmosphere();
        (float Rate, float Walk, float Sprint) baseline = default;
        await Server.WaitPost(() =>
        {
            baseline = ReadStats(SEntMan, SPlayer);
            Grant(SPlayer);
        });

        async Task Check(bool active)
        {
            await RunTicks(8);
            (float Rate, float Walk, float Sprint) server = default;
            await Server.WaitPost(() => server = ReadStats(SEntMan, SPlayer));
            await Server.WaitAssertion(() =>
            {
                Assert.That(server.Rate, Is.EqualTo(baseline.Rate * (active ? 2 : 1)));
                Assert.That(server.Walk, Is.EqualTo(baseline.Walk * (active ? .5f : 1)));
                Assert.That(server.Sprint, Is.EqualTo(baseline.Sprint * (active ? .5f : 1)));
            });
            await Client.WaitAssertion(() =>
            {
                Assert.That(ReadStats(CEntMan, CPlayer), Is.EqualTo(server));
                Assert.That(CEntMan.HasComponent<MartialModifiersComponent>(CPlayer), Is.EqualTo(active));
            });
        }

        void Give()
        {
            Apply("SunriseTestRate", 2);
            Apply("SunriseJudoSlow", .5f);
        }

        await Server.WaitPost(Give);
        await Check(true);
        await Client.WaitPost(() =>
        {
            var comp = CEntMan.GetComponent<MartialModifiersComponent>(CPlayer);
            var state = CEntMan.GetComponentState(CEntMan.EventBus, comp, null, GameTick.Zero);
            for (var i = 0; i < 2; i++)
            {
                var restore = new ComponentHandleState(state, null);
                CEntMan.EventBus.RaiseComponentEvent(CPlayer, comp, ref restore);
                if (i == 0)
                    comp.Entries.Clear();
                CEntMan.System<MovementSpeedModifierSystem>().RefreshMovementSpeedModifiers(CPlayer);
            }
        });
        await Client.WaitAssertion(() =>
        {
            var comp = CEntMan.GetComponent<MartialModifiersComponent>(CPlayer);
            Assert.That(comp.Entries, Has.Count.EqualTo(2));
            Assert.That(comp.NextExpiry, Is.Not.Null);
        });
        await Check(true);
        await RunTicks(Ticks(5));
        await Check(false);
        await Server.WaitPost(Give);
        await Check(true);
        await Server.WaitPost(() => SEntMan.RemoveComponent<MartialKnowledgeComponent>(SPlayer));
        await Check(false);
    }

    [Test]
    public async Task M10BudgetAndValidation()
    {
        var target = ToServer(await SpawnTarget("MobHuman"));
        var results = new List<MartialExecutionResult>();
        MartialMovePrototype boundary = default!;
        MartialMovePrototype overflow = default!;
        MartialMovePrototype missing = default!;
        MartialMovePrototype CopyMove()
        {
            SProtoMan.TryGetMapping<MartialMovePrototype>(MoveId, out var mapping);
            return Server.ResolveDependency<ISerializationManager>().Read<MartialMovePrototype>(mapping!, notNullableOverride: true);
        }

        await Server.WaitPost(() =>
        {
            Grant(SPlayer);
            var flags = Enumerable.Repeat<MartialEffect>(new MartialSetFlag { Flag = "count" }, 253).ToArray();
            boundary = CopyMove();
            boundary.StaminaCost = new MartialValue { Constant = 1 };
            boundary.Effects = [.. boundary.Effects, new MartialBranch { Then = flags }];
            overflow = CopyMove();
            overflow.StaminaCost = boundary.StaminaCost;
            overflow.Effects = [.. boundary.Effects, new MartialApplyModifier { Modifier = "SunriseJudoSlow" }];
            missing = CopyMove();
            missing.StaminaCost = boundary.StaminaCost;
            missing.Effects = [.. missing.Effects, new MartialApplyModifier { Modifier = "SunriseMissingModifier" }];

            results.Add(Execute(SPlayer, target, 1, overflow));
            results.Add(Execute(SPlayer, target, 2, missing));
        });
        await Server.WaitAssertion(() =>
        {
            Assert.That(results, Is.All.EqualTo(MartialExecutionResult.Rejected));
            Assert.That(SEntMan.HasComponent<MartialModifiersComponent>(target), Is.False);
            Assert.That(SEntMan.System<SharedStaminaSystem>().GetStaminaDamage(SPlayer), Is.Zero);

            var styles = SEntMan.System<SharedMartialPrototypeSystem>();
            var original = styles.Catalog;
            void Validate(MartialMovePrototype move)
            {
                var moves = original.Moves.ToDictionary();
                moves[MoveId] = move;
                styles.ValidateCatalog(original with { Moves = moves.ToFrozenDictionary() });
            }
            Validate(boundary);
            Assert.Throws<InvalidOperationException>(() => Validate(overflow));
            Assert.Throws<InvalidOperationException>(() => Validate(missing));
            SProtoMan.TryGetMapping<MartialModifierPrototype>("SunriseJudoSlow", out var mapping);
            Action<MartialModifierPrototype>[] corruptions =
            [
                mod => mod.Duration = float.NaN,
                mod => mod.Value.Constant = float.PositiveInfinity,
                mod => mod.Operation = MartialOperation.Set,
                mod => mod.Stacking = MartialStacking.Strongest,
                mod => mod.Expiry = MartialExpiry.Independent,
                mod => mod.Scope = MartialScope.Pair,
                mod => mod.Stat = MartialStat.ExtraDamage,
            ];
            foreach (var corrupt in corruptions)
            {
                var invalid = Server.ResolveDependency<ISerializationManager>()
                    .Read<MartialModifierPrototype>(mapping!, notNullableOverride: true);
                corrupt(invalid);
                var modifiers = original.Modifiers.ToDictionary();
                modifiers["SunriseJudoSlow"] = invalid;
                Assert.Throws<InvalidOperationException>(() =>
                    styles.ValidateCatalog(original with { Modifiers = modifiers.ToFrozenDictionary() }));
            }
            Assert.That(styles.Catalog, Is.SameAs(original));
        });
        await Server.WaitPost(() => results.Add(Execute(SPlayer, target, 3, boundary)));
        await Server.WaitAssertion(() =>
        {
            Assert.That(results.Last(), Is.EqualTo(MartialExecutionResult.Completed));
            Assert.That(SEntMan.GetComponent<MartialModifiersComponent>(target).Entries, Has.Count.EqualTo(1));
            Assert.That(SEntMan.System<SharedStaminaSystem>().GetStaminaDamage(SPlayer), Is.EqualTo(1));
        });
    }

    [Test]
    public async Task M10ProjectedStacksAndOptionalRollback()
    {
        // Пока клиент получает цель, в вакууме может пройти очередной тик баротравмы.
        await AddAtmosphere();
        var target = ToServer(await SpawnTarget("MobHuman"));
        MartialExecutionResult result = default;
        var delta = 0;

        int Blunt() => SEntMan.System<DamageableSystem>()
            .GetPositiveDamage((target, SEntMan.GetComponent<DamageableComponent>(target)))
            .DamageDict.GetValueOrDefault("Blunt").Value;

        await Server.WaitPost(() =>
        {
            SEntMan.EnsureComponent<TestListenerComponent>(target);
            Grant(SPlayer);
            SProtoMan.TryGetMapping<MartialMovePrototype>(MoveId, out var mapping);
            var move = Server.ResolveDependency<ISerializationManager>().Read<MartialMovePrototype>(mapping!, notNullableOverride: true);
            var stack = new MartialApplyModifier { Subject = MartialSubject.User, Modifier = "SunriseTestSum" };
            move.Effects =
            [
                stack,
                new MartialBranch
                {
                    Required = false,
                    Then = [stack, new MartialApplyModifier { Subject = MartialSubject.Weapon, Modifier = "SunriseTestRate" }],
                },
                stack,
                new MartialDamage { DamageType = "Blunt", Amount = new MartialValue { Constant = 10 } },
            ];
            var before = Blunt();
            result = Execute(SPlayer, target, 1, move);
            delta = Blunt() - before;
        });
        await Server.WaitAssertion(() =>
        {
            Assert.That(result, Is.EqualTo(MartialExecutionResult.Completed));
            Assert.That(Current.Entries.Single().Stacks, Is.EqualTo(2));
            Assert.That(Current.Stats.ExtraDamage, Is.EqualTo(4));
            // Проверяем единственный пакет приёма независимо от накопленного урона цели.
            var packets = GetEvents<DamageDealtEvent>(target).Where(e => e.Origin == SPlayer).ToArray();
            Assert.That(packets, Has.Length.EqualTo(1));
            Assert.That(packets[0].Damage.DamageDict["Blunt"].Value, Is.EqualTo(1400));
            Assert.That(delta, Is.EqualTo(1400));
        });
    }
}
