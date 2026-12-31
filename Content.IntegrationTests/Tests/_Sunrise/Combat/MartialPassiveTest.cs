#nullable enable
using System.Collections.Frozen;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.IntegrationTests.Tests.Helpers;
using Content.IntegrationTests.Tests.Interaction;
using Content.Server._Sunrise.Combat.MartialArts.Components;
using Content.Server._Sunrise.Combat.MartialArts.Systems;
using Content.Server.Mind;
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
using Content.Shared.Damage.Systems;
using Content.Shared.Inventory;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Weapons.Melee;
using Robust.Shared.GameObjects;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Serialization.Manager;

namespace Content.IntegrationTests.Tests._Sunrise.Combat;

public sealed class MartialPassiveTest : InteractionTest
{
    protected override string PlayerPrototype => "MobHuman";

    public MartialPassiveTest()
    {
        PreTestAddOverride(Side.Server, SunriseCCVars.DamagePositiveVariance.Name, 0f);
        PreTestAddOverride(Side.Server, SunriseCCVars.DamageNegativeVariance.Name, 0f);
    }

    [TestPrototypes]
    private const string Prototypes = """
        - type: sunriseMartialModifier
          id: SunrisePassivePower
          stat: ExtraDamage
          operation: Add
          value: 2
          duration: 1

        - type: sunriseMartialPassive
          id: SunrisePassiveAlways
          mode: State
          modifiers: [SunrisePassivePower]

        - type: sunriseMartialPassive
          parent: SunrisePassiveAlways
          id: SunrisePassiveFull
          fullOnly: true

        - type: sunriseMartialPassive
          parent: SunrisePassiveAlways
          id: SunrisePassiveEmpty
          conditions:
          - kind: All
            conditions:
            - { kind: FreeHands, subject: User, min: 2 }
            - kind: Any
              conditions:
              - { kind: Alive, subject: User }
              - { kind: Critical, subject: User }

        - type: sunriseMartialPassive
          parent: SunrisePassiveAlways
          id: SunrisePassiveNoBaton
          conditions:
          - kind: Not
            conditions:
            - { kind: Weapon, subject: User, tag: Stunbaton }

        - type: sunriseMartialPassive
          parent: SunrisePassiveAlways
          id: SunrisePassiveUnarmed
          conditions:
          - { kind: Unarmed, subject: User }

        - type: sunriseMartialPassive
          parent: SunrisePassiveAlways
          id: SunrisePassiveStill
          conditions:
          - { kind: Speed, subject: User, max: 0.01 }

        - type: sunriseMartialPassive
          id: SunrisePassiveStart
          trigger: [Movement]
          effects:
          - !type:MartialAddCounter { subject: User, counter: start, amount: 1 }

        - type: sunriseMartialPassive
          id: SunrisePassiveStop
          trigger: [Stationary]
          effects:
          - !type:MartialAddCounter { subject: User, counter: stop, amount: 1 }

        - type: sunriseMartialEffectSet
          id: SunrisePassiveSet
          effects:
          - !type:MartialAddCounter { subject: User, counter: hit, amount: 1 }
          - !type:MartialApplyModifier { modifier: SunriseJudoSlow }

        - type: sunriseMartialPassive
          id: SunrisePassiveHit
          trigger: [UnarmedHit]
          cooldown: 1
          chance: 1
          conditions:
          - { kind: DealtDamage }
          effects:
          - !type:MartialRunSet { set: SunrisePassiveSet }

        - type: sunriseMartialPassive
          id: SunrisePassiveNever
          trigger: [UnarmedHit]
          chance: 0
          effects:
          - !type:MartialAddCounter { subject: User, counter: never, amount: 1 }

        - type: sunriseMartialPassive
          id: SunrisePassiveIncoming
          trigger: [IncomingAttack]
          conditions:
          - { kind: Down, subject: Target, sample: Snapshot }
          - { kind: Standing, subject: User, sample: Snapshot }
          effects:
          - !type:MartialAddCounter { subject: User, counter: received, amount: 1, scope: Pair }

        - type: sunriseMartialPassive
          id: SunrisePassiveBefore
          trigger: [IncomingAttack]
          phase: Before
          effects:
          - !type:MartialAddCounter { subject: User, counter: before, amount: 1 }
          - !type:MartialAddCounter { subject: User, counter: base, amount: { source: BaseDamage } }
          - !type:MartialSpendStamina { subject: User, amount: 3 }

        - type: sunriseMartialPassive
          id: SunrisePassiveRejected
          trigger: [UnarmedHit]
          phase: Before
          cooldown: 10
          effects:
          - !type:MartialDamage { damageType: Blunt, amount: 20 }
          - !type:MartialSpendStamina { subject: User, amount: 100000 }

        - type: sunriseMartialPassive
          id: SunrisePassiveMiss
          trigger: [Miss]
          effects:
          - !type:MartialAddCounter { subject: User, counter: miss, amount: 1 }
          - !type:MartialAddCounter
            subject: User
            counter: invalid
            amount: 1
            required: false
            conditions:
            - { kind: Alive, subject: Target, invert: true }

        - type: sunriseMartialArt
          parent: SunriseBaseMartialArt
          id: SunrisePassiveBasic
          name: sunrise-martial-judo
          passives: [SunrisePassiveAlways, SunrisePassiveHit]

        - type: sunriseMartialArt
          parent: SunriseBaseMartialArt
          id: SunrisePassiveLimited
          name: sunrise-martial-judo
          passives: [SunrisePassiveAlways, SunrisePassiveFull]

        - type: sunriseMartialArt
          parent: SunriseBaseMartialArt
          id: SunrisePassiveMotion
          name: sunrise-martial-judo
          passives: [SunrisePassiveEmpty, SunrisePassiveNoBaton, SunrisePassiveUnarmed, SunrisePassiveStill, SunrisePassiveStart, SunrisePassiveStop]

        - type: sunriseMartialArt
          parent: SunriseBaseMartialArt
          id: SunrisePassiveReactions
          name: sunrise-martial-judo
          passives: [SunrisePassiveHit, SunrisePassiveNever, SunrisePassiveIncoming, SunrisePassiveBefore, SunrisePassiveMiss, SunrisePassiveRejected]
        """;

    private const string Basic = "SunrisePassiveBasic";
    private MartialGrantSystem Grants => SEntMan.System<MartialGrantSystem>();
    private SharedCombatActionSystem Actions => SEntMan.System<SharedCombatActionSystem>();
    private MartialEvaluationSystem Evaluation => SEntMan.System<MartialEvaluationSystem>();
    private MartialModifiersComponent Modifiers(EntityUid uid) => SEntMan.GetComponent<MartialModifiersComponent>(uid);
    private bool HasModifiers(EntityUid uid) => SEntMan.HasComponent<MartialModifiersComponent>(uid);

    private void Hit(EntityUid user, EntityUid target, long id, bool damage = true)
    {
        var snapshot = Actions.Capture(user, target);
        var ev = new SunriseCombatResolvedEvent(id, user, target, SunriseCombatAction.UnarmedHit, user,
            Snapshot: snapshot with { User = snapshot.User with { Down = true } }, DealtDamage: damage);
        SEntMan.EventBus.RaiseLocalEvent(user, ref ev);
    }

    [Test]
    public async Task P01StateWithoutMoves()
    {
        await Server.WaitPost(() =>
        {
            Grants.GrantPermanent(SPlayer, Basic, false);
            var repeat = new MartialKnowledgeChangedEvent(Basic, Basic, false);
            SEntMan.EventBus.RaiseLocalEvent(SPlayer, ref repeat);
        });
        await RunTicks((int) Math.Ceiling(1.1 / TickPeriod));
        await Server.WaitAssertion(() =>
        {
            var comp = Modifiers(SPlayer);
            Assert.That(comp.Entries.Single().ExpiresAt, Is.Null);
            Assert.That(comp.Stats.ExtraDamage, Is.EqualTo(2));
            Assert.That(SEntMan.HasComponent<MartialModifierTimerComponent>(SPlayer), Is.False);
            Assert.That(SEntMan.HasComponent<MartialPassiveComponent>(SPlayer), Is.False);
            Assert.That(SEntMan.HasComponent<MartialRuntimeComponent>(SPlayer), Is.False);
        });
        await Server.WaitPost(() => SEntMan.RemoveComponent<MartialKnowledgeComponent>(SPlayer));
        await Server.WaitAssertion(() => Assert.That(HasModifiers(SPlayer), Is.False));
    }

    [Test]
    public async Task P02MotionAndHands()
    {
        var paper = await SpawnEntity("Paper", ToServer(TargetCoords));
        var baton = await SpawnEntity("Stunbaton", ToServer(TargetCoords));
        var physics = SEntMan.System<SharedPhysicsSystem>();
        var observations = new List<string[]>();
        void Record() => observations.Add(Modifiers(SPlayer).Entries.Select(e => e.SourceKey.Ability).ToArray());
        await Server.WaitPost(() =>
        {
            Grants.GrantPermanent(SPlayer, "SunrisePassiveMotion", false);
            Record();
            HandSys.TryPickupAnyHand(SPlayer, paper);
            HandSys.SwapHands(SPlayer);
        });
        await RunTicks(2);
        await Server.WaitPost(() =>
        {
            Record();
            SEntMan.DeleteEntity(paper);
            HandSys.TryPickupAnyHand(SPlayer, baton);
            HandSys.SwapHands(SPlayer);
        });
        await RunTicks(2);
        await Server.WaitPost(() =>
        {
            Record();
            SEntMan.DeleteEntity(baton);
            physics.SetLinearVelocity(SPlayer, Vector2.UnitX * 4);
        });
        await RunTicks(2);
        await Server.WaitPost(() =>
        {
            Record();
            physics.SetLinearVelocity(SPlayer, Vector2.Zero);
        });
        await RunTicks(2);
        await Server.WaitAssertion(() =>
        {
            Assert.That(observations[0], Has.Length.EqualTo(4));
            Assert.That(observations[1], Is.EquivalentTo(new[] { "SunrisePassiveUnarmed", "SunrisePassiveNoBaton", "SunrisePassiveStill" }));
            Assert.That(observations[2], Is.EquivalentTo(new[] { "SunrisePassiveUnarmed", "SunrisePassiveStill" }));
            Assert.That(observations[3], Does.Not.Contain("SunrisePassiveStill"));
            Assert.That(Modifiers(SPlayer).Entries, Has.Count.EqualTo(4));
            Assert.That(Evaluation.GetCounter(SPlayer, "start"), Is.EqualTo(1));
            Assert.That(Evaluation.GetCounter(SPlayer, "stop"), Is.EqualTo(1));
            Assert.That(SEntMan.GetComponent<MartialKnowledgeComponent>(SPlayer).Active?.Id, Is.EqualTo("SunrisePassiveMotion"));
            Assert.That(SEntMan.HasComponent<MartialInputComponent>(SPlayer), Is.False);
        });
    }

    [Test]
    public async Task P03PhasesReplayChanceAndCooldown()
    {
        const string style = "SunrisePassiveReactions";
        var target = ToServer(await SpawnTarget("MobHuman"));
        long first = 0;
        var paid = 0f;
        var packet = 0;
        var before = 0f;
        var after = 0f;
        await Server.WaitPost(() =>
        {
            Grants.GrantPermanent(SPlayer, style, false);
            Grants.GrantPermanent(target, style, false);
            SEntMan.GetComponent<MeleeWeaponComponent>(SPlayer).Damage = new DamageSpecifier { DamageDict = { ["Blunt"] = 13 } };
            first = Actions.NextId();
            var ev = new SunriseBeforeMeleeDamageEvent(first, SPlayer, target, SPlayer, false, new DamageSpecifier());
            SEntMan.EventBus.RaiseLocalEvent(SPlayer, ref ev);
            SEntMan.EventBus.RaiseLocalEvent(SPlayer, ref ev);
            paid = SEntMan.System<SharedStaminaSystem>().GetStaminaDamage(target);
            packet = ev.Damage.GetTotal().Value;
            before = Evaluation.GetCounter(target, "before");
            after = Evaluation.GetCounter(target, "received", SPlayer);
            Hit(SPlayer, target, first);
            Hit(SPlayer, target, first);
            Hit(SPlayer, target, Actions.NextId());
            Hit(SPlayer, target, Actions.NextId(), false);
            var miss = new SunriseCombatResolvedEvent(Actions.NextId(), SPlayer, null, SunriseCombatAction.Miss,
                Snapshot: Actions.Capture(SPlayer, null));
            SEntMan.EventBus.RaiseLocalEvent(SPlayer, ref miss);
            SEntMan.EventBus.RaiseLocalEvent(SPlayer, ref miss);
            SEntMan.System<MetaDataSystem>().SetEntityPaused(SPlayer, true);
        });
        var ticks = (int) Math.Ceiling(1.1 / TickPeriod);
        await RunTicks(ticks);
        await Server.WaitPost(() =>
        {
            SEntMan.System<MetaDataSystem>().SetEntityPaused(SPlayer, false);
            Hit(SPlayer, target, Actions.NextId());
        });
        await Server.WaitAssertion(() =>
        {
            Assert.That(before, Is.EqualTo(1));
            Assert.That(Evaluation.GetCounter(target, "base"), Is.EqualTo(13));
            Assert.That(paid, Is.EqualTo(3));
            Assert.That(packet, Is.Zero);
            Assert.That(after, Is.Zero);
            Assert.That(Evaluation.GetCounter(target, "received", SPlayer), Is.EqualTo(4));
            Assert.That(Evaluation.GetCounter(SPlayer, "hit"), Is.EqualTo(1));
            Assert.That(Evaluation.GetCounter(SPlayer, "miss"), Is.EqualTo(1));
            Assert.That(Evaluation.GetCounter(SPlayer, "invalid"), Is.Zero);
            Assert.That(Evaluation.GetCounter(SPlayer, "never"), Is.Zero);
            var journal = SEntMan.GetComponent<MartialExecutionComponent>(SPlayer);
            Assert.That(journal.Results.Count(e => e.Key.Ability == "SunrisePassiveNever"
                && e.Value == MartialExecutionResult.Rejected), Is.EqualTo(4));
            Assert.That(journal.Cooldowns, Has.Count.EqualTo(1));
        });
        await RunTicks(ticks);
        await Server.WaitPost(() =>
        {
            Hit(SPlayer, target, first);
            Hit(SPlayer, target, Actions.NextId());
        });
        await Server.WaitAssertion(() =>
        {
            Assert.That(Evaluation.GetCounter(SPlayer, "hit"), Is.EqualTo(2));
            Assert.That(Modifiers(target).Entries.Single().SourceKey.Kind, Is.EqualTo(MartialAbilityKind.ReactivePassive));
        });
    }

    [Test]
    public async Task P04LifeSuppressionMindAndShutdown()
    {
        var user = await SpawnEntity("MobHuman", ToServer(TargetCoords));
        var target = await SpawnEntity("MobHuman", ToServer(TargetCoords));
        var other = await SpawnEntity("MobHuman", ToServer(TargetCoords));
        var implant = await SpawnEntity("Paper", ToServer(TargetCoords));
        var minds = SEntMan.System<MindSystem>();
        var mobs = SEntMan.System<MobStateSystem>();
        EntityUid mind = default;
        await Server.WaitPost(() =>
        {
            mind = minds.CreateMind(null).Owner;
            minds.TransferTo(mind, user);
            Grants.GrantPermanent(user, Basic, false);
            Hit(user, target, Actions.NextId());
        });
        await Server.WaitAssertion(() =>
        {
            Assert.That(HasModifiers(user), Is.True);
            Assert.That(Modifiers(target).Entries.Single().ExpiresAt, Is.Not.Null);
        });
        foreach (var state in new[] { MobState.Critical, MobState.Dead, MobState.Alive })
        {
            await Server.WaitPost(() => mobs.ChangeMobState(user, state));
            await Server.WaitAssertion(() =>
            {
                Assert.That(HasModifiers(user), Is.EqualTo(state == MobState.Alive));
                Assert.That(HasModifiers(target), Is.False);
            });
        }

        await RunTicks((int) Math.Ceiling(1.1 / TickPeriod));
        await Server.WaitPost(() =>
        {
            Hit(user, target, Actions.NextId());
            var source = new SunriseGrantMartialArtComponent
            {
                Style = "SunriseJudo",
                GrantMode = MartialGrantMode.Implant,
                ReplacePolicy = MartialReplacePolicy.Override,
            };
            SEntMan.AddComponent(implant, source);
            Grants.TryGrant(user, (implant, source));
        });
        await Server.WaitAssertion(() =>
        {
            Assert.That(HasModifiers(user), Is.False);
            Assert.That(HasModifiers(target), Is.False);
        });
        await Server.WaitPost(() => SEntMan.RemoveComponent<SunriseGrantMartialArtComponent>(implant));
        await Server.WaitAssertion(() => Assert.That(Modifiers(user).Entries, Has.Count.EqualTo(1)));
        await RunTicks((int) Math.Ceiling(1.1 / TickPeriod));
        await Server.WaitPost(() => Hit(user, target, Actions.NextId()));
        await Server.WaitAssertion(() => Assert.That(HasModifiers(target), Is.True));
        await Server.WaitPost(() => minds.TransferTo(mind, other));
        await Server.WaitAssertion(() =>
        {
            Assert.That(HasModifiers(user) || HasModifiers(other) || HasModifiers(target), Is.False);
            Assert.That(SEntMan.GetComponent<MartialKnowledgeComponent>(user).Active, Is.Null);
        });
        await Server.WaitPost(() =>
        {
            Grants.GrantPermanent(other, Basic, false);
            Hit(other, target, Actions.NextId());
        });
        await Server.WaitAssertion(() => Assert.That(HasModifiers(target), Is.True));
        await Server.WaitPost(() => SEntMan.RemoveComponent<MartialKnowledgeComponent>(other));
        await Server.WaitAssertion(() => Assert.That(HasModifiers(other) || HasModifiers(target), Is.False));
    }

    [Test]
    public async Task P05FullOnlyChanges()
    {
        foreach (var restricted in new[] { false, true, true, false })
        {
            await Server.WaitPost(() => Grants.GrantPermanent(SPlayer, "SunrisePassiveLimited", restricted));
            await Server.WaitAssertion(() =>
            {
                var entries = Modifiers(SPlayer).Entries;
                Assert.That(entries.Count(e => e.SourceKey.Ability == "SunrisePassiveAlways"), Is.EqualTo(1));
                Assert.That(entries.Count(e => e.SourceKey.Ability == "SunrisePassiveFull"), Is.EqualTo(restricted ? 0 : 1));
                Assert.That(Modifiers(SPlayer).Stats.ExtraDamage, Is.EqualTo(restricted ? 2 : 4));
            });
        }
    }

    [Test]
    public async Task P06AtomicValidation()
    {
        await Server.WaitPost(() => Grants.GrantPermanent(SPlayer, Basic, false));
        await Server.WaitAssertion(() =>
        {
            var styles = SEntMan.System<SharedMartialPrototypeSystem>();
            var original = styles.Catalog;
            var index = styles.Passives;
            var entries = Modifiers(SPlayer).Entries;
            var serializer = Server.ResolveDependency<ISerializationManager>();
            SProtoMan.TryGetMapping<MartialPassivePrototype>("SunrisePassiveHit", out var mapping);
            SProtoMan.TryGetMapping<MartialEffectSetPrototype>("SunrisePassiveSet", out var setMapping);
            var passive = serializer.Read<MartialPassivePrototype>(mapping!, notNullableOverride: true);
            var set = serializer.Read<MartialEffectSetPrototype>(setMapping!, notNullableOverride: true);
            var passives = original.Passives.ToDictionary();
            passives[passive.ID] = passive;
            var sets = original.Sets.ToDictionary();
            sets[set.ID] = set;
            var candidate = original with { Passives = passives.ToFrozenDictionary(), Sets = sets.ToFrozenDictionary() };
            void Validate() => styles.ValidateCatalog(candidate);
            void Reject(string path)
            {
                var error = Assert.Throws<InvalidOperationException>(Validate);
                Assert.That(error!.Message, Does.Contain(path));
            }

            var node = new MartialCondition { Kind = MartialConditionKind.Dead };
            for (var depth = 1; depth < 16; depth++)
                node = new MartialCondition { Kind = MartialConditionKind.Not, Conditions = [node] };
            set.Effects = [new MartialBranch { Conditions = [node], Then = [new MartialSetFlag { Flag = "ok" }] }];
            Reject("SunrisePassiveHit.Effects[0].Set[SunrisePassiveSet].Effects[0].Conditions");
            passive.AllowDead = true;
            Validate();
            set.Effects[0].Conditions = [new MartialCondition { Kind = MartialConditionKind.All, Conditions = [node] }];
            Reject("SunrisePassiveSet.Effects[0].Conditions");
            set.Effects = [new MartialApplyModifier { Modifier = "SunriseMissingModifier" }];
            Reject("SunrisePassiveSet.Effects[0]");
            set.Effects = [new MartialRunSet { Set = set.ID }];
            Reject("cycle");
            set.Effects = [new MartialSetFlag { Flag = "ok" }];
            passive.Chance = float.NaN;
            Reject("Chance");
            passive.Chance = 1;
            passive.Trigger = [MartialTrigger.Miss];
            passive.Phase = MartialPhase.Before;
            Reject("Phase");
            passive.Mode = MartialPassiveMode.State;
            Reject("Modifiers");
            Assert.That(styles.Catalog, Is.SameAs(original));
            Assert.That(styles.Passives, Is.SameAs(index));
            Assert.That(Modifiers(SPlayer).Entries, Is.SameAs(entries));
        });
    }

    [Test]
    public async Task P07JudoSinglePacketBeforeArmor()
    {
        var bare = ToServer(await SpawnTarget("MobHuman"));
        var armored = await SpawnEntity("MobHuman", ToServer(TargetCoords));
        var vest = await SpawnEntity("ClothingOuterArmorBasic", ToServer(TargetCoords));
        var crowbar = await SpawnEntity("Crowbar", ToServer(TargetCoords));
        await Server.WaitPost(() =>
        {
            SEntMan.System<InventorySystem>().TryEquip(armored, vest, "outerClothing", force: true);
            SEntMan.System<SharedCombatModeSystem>().SetInCombatMode(SPlayer, true);
            foreach (var uid in new[] { SPlayer, bare, armored })
                SEntMan.EnsureComponent<TestListenerComponent>(uid);
            var melee = SEntMan.System<SharedMeleeWeaponSystem>();
            void Attack(EntityUid weapon, EntityUid target)
            {
                var component = SEntMan.GetComponent<MeleeWeaponComponent>(weapon);
                component.NextAttack = SGameTiming.CurTime;
                melee.AttemptLightAttack(SPlayer, weapon, component, target);
            }

            Attack(SPlayer, bare);
            Attack(SPlayer, armored);
            Grants.GrantPermanent(SPlayer, "SunriseJudo", false);
            Attack(SPlayer, bare);
            Attack(SPlayer, armored);
            var hand = SEntMan.GetComponent<MeleeWeaponComponent>(SPlayer);
            hand.NextAttack = SGameTiming.CurTime;
            melee.AttemptLightAttackMiss(SPlayer, SPlayer, hand, ToServer(TargetCoords));
            HandSys.TryPickupAnyHand(SPlayer, crowbar);
            Attack(crowbar, bare);
            SEntMan.RemoveComponent<MartialKnowledgeComponent>(SPlayer);
            Attack(crowbar, bare);
        });
        await Server.WaitAssertion(() =>
        {
            var packets = GetEvents<SunriseBeforeMeleeDamageEvent>(SPlayer).Select(e => e.Damage.DamageDict["Blunt"].Value).ToArray();
            Assert.That(packets, Has.Length.EqualTo(6));
            Assert.That(packets[2] - packets[0], Is.EqualTo(500));
            Assert.That(packets[3] - packets[1], Is.EqualTo(500));
            Assert.That(packets[4], Is.EqualTo(packets[5]));
            var received = GetEvents<DamageDealtEvent>(armored).Select(e => e.Damage.DamageDict["Blunt"].Value).ToArray();
            Assert.That(received, Has.Length.EqualTo(2));
            Assert.That(received[1] - received[0], Is.EqualTo(350).Within(1));
            Assert.That(GetEvents<DamageDealtEvent>(bare).Count(), Is.EqualTo(4));
            Assert.That(GetEvents<SunriseCombatResolvedEvent>(SPlayer).Count(e => e.Action == SunriseCombatAction.Miss), Is.EqualTo(1));
        });
    }
}
