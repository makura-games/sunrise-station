#nullable enable
using System.Linq;
using Content.IntegrationTests.Tests.Helpers;
using Content.IntegrationTests.Tests.Interaction;
using Content.Server._Sunrise.Combat.MartialArts.Components;
using Content.Server._Sunrise.Combat.MartialArts.Systems;
using Content.Shared._Sunrise.Combat;
using Content.Shared._Sunrise.Combat.MartialArts.Components;
using Content.Shared.CombatMode;
using Content.Shared._Sunrise.Combat.MartialArts.Conditions;
using Content.Shared._Sunrise.Combat.MartialArts.Events;
using Content.Shared._Sunrise.Combat.MartialArts.Prototypes;
using Content.Shared._Sunrise.Combat.MartialArts.Systems;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Sunrise.Combat;

public sealed class MartialComboTest : InteractionTest
{
    private const string WaitPairMove = "SunriseReviewWaitPair";
    private const string LongMove = "SunriseReviewLong";
    private const string OverlapMove = "SunriseReviewOverlap";
    private const string DoubleDisarmMove = "SunriseReviewDoubleDisarm";
    private const string TargetChangeArt = "SunriseReviewTargetChangeArt";
    private const string AnyImmediateArt = "SunriseReviewAnyImmediateArt";

    private sealed class MartialMoveListenerSystem : TestListenerSystem<MartialMoveMatchedEvent>
    {
        public bool RejectNext;

        protected override void OnDirectedEvent(Entity<TestListenerComponent> ent, ref MartialMoveMatchedEvent args)
        {
            if (RejectNext)
            {
                RejectNext = false;
                args.Succeeded = false;
            }

            base.OnDirectedEvent(ent, ref args);
        }
    }

    // Нейтральный эффект сохраняет проверки распознавания независимыми от позы, гравитации и ресурсов цели.
    [TestPrototypes]
    private const string MartialComboPrototypes = """
        - type: sunriseMartialMove
          id: SunriseReviewWaitPair
          sequence: [Disarm, Harm]
          matchMode: WaitForLonger
          waitTime: 1
          priority: 10
          effects: [!type:StaminaDamage { damage: 0 }]

        - type: sunriseMartialMove
          id: SunriseReviewLong
          sequence: [Disarm, Harm, Hug]
          priority: 20
          effects: [!type:StaminaDamage { damage: 0 }]

        - type: sunriseMartialMove
          id: SunriseReviewOverlap
          sequence: [Harm, Hug]
          priority: 100
          effects: [!type:StaminaDamage { damage: 0 }]

        - type: sunriseMartialMove
          id: SunriseReviewImpossibleLong
          sequence: [Disarm, Harm, { kind: Hug, minGap: 2 }]
          effects: [!type:StaminaDamage { damage: 0 }]

        - type: sunriseMartialMove
          id: SunriseReviewImpossibleDurationLong
          sequence: [Disarm, Harm, { kind: Harm, minGap: 0.6 }, { kind: Harm, minGap: 0.6 }]
          maxDuration: 1
          effects: [!type:StaminaDamage { damage: 0 }]

        - type: sunriseMartialMove
          id: SunriseReviewDoubleDisarm
          sequence: [Disarm, Disarm]
          effects: [!type:StaminaDamage { damage: 0 }]

        - type: sunriseMartialMove
          id: SunriseReviewImmediate
          sequence: [SelfDisarm]
          cooldown: 10
          effects: [!type:StaminaDamage { damage: 0 }]

        - type: sunriseMartialMove
          id: SunriseReviewDeadTarget
          sequence: [Hug]
          effects: [!type:StaminaDamage { damage: 0 }]

        - type: sunriseMartialArt
          id: SunriseReviewWaitArt
          rules: SunriseBaseRules
          name: sunrise-martial-test-style
          moves: [SunriseReviewWaitPair, SunriseReviewLong, SunriseReviewOverlap, SunriseReviewDeadTarget]

        - type: sunriseMartialArt
          id: SunriseReviewImpossibleArt
          rules: SunriseBaseRules
          name: sunrise-martial-test-style
          moves: [SunriseReviewWaitPair, SunriseReviewImpossibleLong]

        - type: sunriseMartialArt
          id: SunriseReviewImpossibleDurationArt
          rules: SunriseBaseRules
          name: sunrise-martial-test-style
          moves: [SunriseReviewWaitPair, SunriseReviewImpossibleDurationLong]

        - type: sunriseMartialArt
          id: SunriseReviewHistoryArt
          rules: SunriseBaseRules
          name: sunrise-martial-test-style
          moves: [SunriseReviewImmediate]

        - type: sunriseMartialMove
          id: SunriseReviewTargetChangePair
          sequence: [Disarm, Harm]
          targetPolicy: Any
          matchMode: WaitForLonger
          waitTime: 5
          priority: 10
          effects: [!type:StaminaDamage { damage: 0 }]

        - type: sunriseMartialMove
          id: SunriseReviewTargetChangeLong
          sequence: [Disarm, Harm, Harm]
          targetPolicy: Any
          priority: 20
          effects: [!type:StaminaDamage { damage: 0 }]

        - type: sunriseMartialArt
          id: SunriseReviewTargetChangeArt
          rules: SunriseBaseRules
          name: sunrise-martial-test-style
          moves: [SunriseReviewTargetChangePair, SunriseReviewTargetChangeLong, SunriseReviewAnySuffix]

        - type: sunriseMartialMove
          id: SunriseReviewAnySuffix
          sequence: [Harm, Hug]
          targetPolicy: Any
          effects: [!type:StaminaDamage { damage: 0 }]

        - type: sunriseMartialMove
          id: SunriseReviewAnyImmediate
          sequence: [Disarm, Harm]
          targetPolicy: Any
          effects: [!type:StaminaDamage { damage: 0 }]

        - type: sunriseMartialArt
          id: SunriseReviewAnyImmediateArt
          rules: SunriseBaseRules
          name: sunrise-martial-test-style
          moves: [SunriseReviewAnyImmediate]

        - type: sunriseMartialMove
          id: SunriseReviewFirst
          sequence: [Harm]
          cooldown: 10
          cooldownGroup: TestPair
          groupCooldown: 2
          consume: Matched
          effects: [!type:StaminaDamage { damage: 0 }]

        - type: sunriseMartialMove
          id: SunriseReviewSecond
          sequence: [Hug]
          cooldownGroup: TestPair
          consume: Keep
          effects: [!type:StaminaDamage { damage: 0 }]

        - type: sunriseMartialMove
          id: SunriseReviewHeld
          sequence: [Grab]
          targetPolicy: Held
          effects: [!type:StaminaDamage { damage: 0 }]

        - type: sunriseMartialArt
          id: SunriseReviewPolicies
          rules: SunriseBaseRules
          exclusiveGroup: TestPolicies
          name: sunrise-martial-test-style
          moves: [SunriseReviewFirst, SunriseReviewSecond, SunriseReviewHeld, SunriseReviewImmediate]

        - type: sunriseMartialMove
          id: SunriseReviewFourthGap
          sequence: [Disarm, Harm, { kind: Hug, minGap: 0.2 }, { kind: Harm, minGap: 1 }]
          effects: [!type:StaminaDamage { damage: 0 }]

        - type: sunriseMartialArt
          id: SunriseReviewFourthGapArt
          rules: SunriseBaseRules
          name: sunrise-martial-test-style
          moves: [SunriseReviewWaitPair, SunriseReviewFourthGap]

        - type: sunriseMartialMove
          id: SunriseReviewOnlyDead
          sequence: [Hug]
          allowDead: true
          conditions: [!type:MobStateCondition { mobstate: Dead }]
          effects: [!type:StaminaDamage { damage: 0 }]

        - type: sunriseMartialArt
          id: SunriseReviewKeepSeries
          rules: SunriseBaseRules
          resetOn: []
          name: sunrise-martial-test-style
          moves: [SunriseReviewGroupedDead]

        - type: sunriseMartialMove
          id: SunriseReviewGroupedDead
          sequence: [Hug]
          allowDead: true
          conditions: [!type:MobStateCondition { mobstate: Dead }]
          effects: [!type:StaminaDamage { damage: 0 }]

        - type: sunriseMartialArt
          id: SunriseReviewDeadArt
          rules: SunriseBaseRules
          name: sunrise-martial-test-style
          moves: [SunriseReviewOnlyDead]
        """;

    protected override string PlayerPrototype => "MobHuman";

    [Test]
    public async Task ValidateAllMartialMoves()
    {
        await Server.WaitAssertion(() => Assert.Multiple(() =>
        {
            foreach (var move in SProtoMan.EnumeratePrototypes<MartialMovePrototype>())
            {
                foreach (var error in move.Validate())
                    Assert.Fail(error);
            }

            var step = new MartialStep { Kind = MartialInput.Hug, MaxGap = float.MaxValue, RequireDamage = true };
            var errors = step.Validate("SunriseInvalid", 2).ToArray();
            Assert.That(errors, Has.Some.Contains("SunriseInvalid.Step[2].MaxGap"));
            Assert.That(errors, Has.Some.Contains("SunriseInvalid.Step[2].RequireDamage"));
        }));
    }

    [Test]
    public async Task MatcherHonorsWindowAndOverlappingPriorities()
    {
        string? bestMove = null;
        bool stalePairMatched = false;
        bool belowWindowMatched = false;
        bool atWindowMatched = false;
        await Server.WaitPost(() =>
        {
            var pair = SProtoMan.Index<MartialMovePrototype>(WaitPairMove);
            var longMove = SProtoMan.Index<MartialMovePrototype>(LongMove);
            var overlap = SProtoMan.Index<MartialMovePrototype>(OverlapMove);
            var history = new[]
            {
                Input(1, default, null, MartialInput.Disarm, TimeSpan.Zero),
                Input(2, default, null, MartialInput.Harm, TimeSpan.FromSeconds(0.1)),
                Input(3, default, null, MartialInput.Hug, TimeSpan.FromSeconds(0.2)),
            };
            bestMove = MartialMatcher.Best(MartialMatcher.FindCandidates([pair, longMove, overlap], history,
                TimeSpan.FromSeconds(5)))?.Move.ID;

            var doubleDisarm = SProtoMan.Index<MartialMovePrototype>(DoubleDisarmMove);
            stalePairMatched = MartialMatcher.FindCandidates([doubleDisarm],
                [Input(4, default, null, MartialInput.Disarm, TimeSpan.Zero),
                    Input(5, default, null, MartialInput.Disarm, TimeSpan.FromSeconds(7))],
                TimeSpan.FromSeconds(5)).Any(candidate => candidate.Complete);
            belowWindowMatched = MartialMatcher.FindCandidates([doubleDisarm],
                [Input(6, default, null, MartialInput.Disarm, TimeSpan.Zero),
                    Input(7, default, null, MartialInput.Disarm, TimeSpan.FromMilliseconds(4990))],
                TimeSpan.FromSeconds(5)).Any(candidate => candidate.Complete);
            atWindowMatched = MartialMatcher.FindCandidates([doubleDisarm],
                [Input(8, default, null, MartialInput.Disarm, TimeSpan.Zero),
                    Input(9, default, null, MartialInput.Disarm, TimeSpan.FromSeconds(5))],
                TimeSpan.FromSeconds(5)).Any(candidate => candidate.Complete);
        });

        await Server.WaitAssertion(() =>
        {
            Assert.That(bestMove, Is.EqualTo("SunriseReviewOverlap"));
            Assert.That(stalePairMatched, Is.False);
            Assert.That(belowWindowMatched, Is.True);
            Assert.That(atWindowMatched, Is.False);
        });
    }

    [TestCase("SunriseReviewImpossibleArt")]
    [TestCase("SunriseReviewFourthGapArt")]
    public async Task ImpossibleContinuationDoesNotDelayShortMove(string style)
    {
        var target = ToServer(await SpawnTarget("MobHuman"));
        await Server.WaitPost(() =>
        {
            SEntMan.System<MartialGrantSystem>().GrantPermanent(SPlayer, style, false);
            SEntMan.EnsureComponent<TestListenerComponent>(SPlayer);
            var time = SGameTiming.CurTime;
            RaiseInput(1, target, MartialInput.Disarm, time);
            RaiseInput(2, target, MartialInput.Harm, time + TimeSpan.FromMilliseconds(100));
        });

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.HasComponent<MartialPendingComponent>(SPlayer), Is.False);
            Assert.That(GetEvents<MartialMoveMatchedEvent>(SPlayer).Select(ev => ev.Move.ID),
                Is.EqualTo(new[] { "SunriseReviewWaitPair" }));
        });
    }

    [Test]
    public async Task ImpossibleRemainingDurationDoesNotDelayShortMove()
    {
        var target = ToServer(await SpawnTarget("MobHuman"));
        await Server.WaitPost(() =>
        {
            SEntMan.System<MartialGrantSystem>().GrantPermanent(SPlayer, "SunriseReviewImpossibleDurationArt", false);
            SEntMan.EnsureComponent<TestListenerComponent>(SPlayer);
            var time = SGameTiming.CurTime;
            RaiseInput(1, target, MartialInput.Disarm, time);
            RaiseInput(2, target, MartialInput.Harm, time + TimeSpan.FromMilliseconds(100));
        });

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.HasComponent<MartialPendingComponent>(SPlayer), Is.False);
            Assert.That(GetEvents<MartialMoveMatchedEvent>(SPlayer).Select(ev => ev.Move.ID),
                Is.EqualTo(new[] { "SunriseReviewWaitPair" }));
        });
    }

    [Test]
    public async Task WaitForLongerChoosesHigherPriorityOverlappingSuffix()
    {
        var target = ToServer(await SpawnTarget("MobHuman"));
        await Server.WaitPost(() =>
        {
            SEntMan.System<MartialGrantSystem>().GrantPermanent(SPlayer, "SunriseReviewWaitArt", false);
            SEntMan.EnsureComponent<TestListenerComponent>(SPlayer);
            var time = SGameTiming.CurTime;
            RaiseInput(1, target, MartialInput.Disarm, time);
            RaiseInput(2, target, MartialInput.Harm, time + TimeSpan.FromMilliseconds(100));
            RaiseInput(3, target, MartialInput.Hug, time + TimeSpan.FromMilliseconds(200));
        });

        await Server.WaitAssertion(() =>
        {
            Assert.That(GetEvents<MartialMoveMatchedEvent>(SPlayer).Select(ev => ev.Move.ID),
                Is.EqualTo(new[] { "SunriseReviewOverlap" }));
            Assert.That(SEntMan.HasComponent<MartialPendingComponent>(SPlayer), Is.False);
        });
    }

    [TestCase(MartialInput.Harm, "SunriseReviewTargetChangeLong")]
    [TestCase(MartialInput.Hug, "SunriseReviewAnySuffix")]
    public async Task WaitForLongerAnyContinuationAllowsTargetChange(MartialInput action, string expected)
    {
        var firstTarget = ToServer(await SpawnTarget("MobHuman"));
        var secondTargetCoords = SEntMan.GetNetCoordinates(Transform.WithEntityId(
            MapData.GridCoords.Offset(new System.Numerics.Vector2(0.5f, 1.5f)), MapData.MapUid));
        var secondTarget = ToServer(await SpawnTarget("MobHuman", secondTargetCoords));
        var startTime = TimeSpan.Zero;
        await Server.WaitPost(() =>
        {
            SEntMan.System<MartialGrantSystem>().GrantPermanent(SPlayer, TargetChangeArt, false);
            SEntMan.EnsureComponent<TestListenerComponent>(SPlayer);
            startTime = SGameTiming.CurTime;
            RaiseInput(1, firstTarget, MartialInput.Disarm, startTime);
            RaiseInput(2, firstTarget, MartialInput.Harm, startTime + TimeSpan.FromMilliseconds(100));
        });
        await Server.WaitAssertion(() => Assert.That(SEntMan.HasComponent<MartialPendingComponent>(SPlayer), Is.True));

        await Server.WaitPost(() => RaiseInput(3, secondTarget, action,
            startTime + TimeSpan.FromMilliseconds(200)));
        await Server.WaitAssertion(() =>
        {
            Assert.That(GetEvents<MartialMoveMatchedEvent>(SPlayer).Select(ev => ev.Move.ID),
                Is.EqualTo(new[] { expected }));
            Assert.That(SEntMan.HasComponent<MartialPendingComponent>(SPlayer), Is.False);
        });
    }

    [Test]
    public async Task AnyMoveCanContinueAfterTargetChangeWithoutPendingMove()
    {
        var firstTarget = ToServer(await SpawnTarget("MobHuman"));
        var secondTarget = ToServer(await SpawnTarget("MobHuman",
            SEntMan.GetNetCoordinates(Transform.WithEntityId(
                MapData.GridCoords.Offset(new System.Numerics.Vector2(0.5f, 1.5f)), MapData.MapUid))));
        await Server.WaitPost(() =>
        {
            SEntMan.System<MartialGrantSystem>().GrantPermanent(SPlayer, AnyImmediateArt, false);
            SEntMan.EnsureComponent<TestListenerComponent>(SPlayer);
            var time = SGameTiming.CurTime;
            RaiseInput(1, firstTarget, MartialInput.Disarm, time);
            RaiseInput(2, secondTarget, MartialInput.Harm, time + TimeSpan.FromMilliseconds(100));
        });

        await Server.WaitAssertion(() =>
            Assert.That(GetEvents<MartialMoveMatchedEvent>(SPlayer).Select(ev => ev.Move.ID),
                Is.EqualTo(new[] { "SunriseReviewAnyImmediate" })));
    }

    [Test]
    public async Task PendingMoveExpiresAndCommits()
    {
        var target = ToServer(await SpawnTarget("MobHuman"));
        await Server.WaitPost(() =>
        {
            SEntMan.System<MartialGrantSystem>().GrantPermanent(SPlayer, "SunriseReviewWaitArt", false);
            SEntMan.EnsureComponent<TestListenerComponent>(SPlayer);
            var time = SGameTiming.CurTime;
            RaiseInput(1, target, MartialInput.Disarm, time);
            RaiseInput(2, target, MartialInput.Harm, time + TimeSpan.FromMilliseconds(100));
        });
        await Server.WaitAssertion(() => Assert.That(SEntMan.HasComponent<MartialPendingComponent>(SPlayer), Is.True));

        await RunTicks(100);
        await Server.WaitAssertion(() =>
        {
            Assert.That(GetEvents<MartialMoveMatchedEvent>(SPlayer).Select(ev => ev.Move.ID),
                Is.EqualTo(new[] { "SunriseReviewWaitPair" }));
            Assert.That(SEntMan.HasComponent<MartialPendingComponent>(SPlayer), Is.False);
        });
    }

    [Test]
    public async Task DeadTargetCancelsPendingAndRejectsImmediateMove()
    {
        var target = ToServer(await SpawnTarget("MobHuman"));
        await Server.WaitPost(() =>
        {
            SEntMan.System<MartialGrantSystem>().GrantPermanent(SPlayer, "SunriseReviewWaitArt", false);
            SEntMan.EnsureComponent<TestListenerComponent>(SPlayer);
            var time = SGameTiming.CurTime;
            RaiseInput(1, target, MartialInput.Disarm, time);
            RaiseInput(2, target, MartialInput.Harm, time + TimeSpan.FromMilliseconds(100));
            SEntMan.System<MobStateSystem>().ChangeMobState(target, MobState.Dead);
        });

        await RunTicks(1);
        await Server.WaitPost(() => RaiseInput(3, target, MartialInput.Hug, SGameTiming.CurTime));
        await Server.WaitAssertion(() =>
        {
            Assert.That(GetEvents<MartialMoveMatchedEvent>(SPlayer), Is.Empty);
            Assert.That(SEntMan.HasComponent<MartialPendingComponent>(SPlayer), Is.False);
        });
    }

    [Test]
    public async Task RejectedMoveKeepsHistoryAndDoesNotStartCooldown()
    {
        await Server.WaitPost(() =>
        {
            SEntMan.System<MartialGrantSystem>().GrantPermanent(SPlayer, "SunriseReviewHistoryArt", false);
            SEntMan.EnsureComponent<TestListenerComponent>(SPlayer);
            ((MartialMoveListenerSystem)GetListenerSystem<MartialMoveMatchedEvent>()).RejectNext = true;
            RaiseInput(1, SPlayer, MartialInput.SelfDisarm, SGameTiming.CurTime);
        });

        await Server.WaitAssertion(() =>
        {
            var runtime = SEntMan.GetComponent<MartialRuntimeComponent>(SPlayer);
            Assert.That(GetEvents<MartialMoveMatchedEvent>(SPlayer).Single().Succeeded, Is.False);
            Assert.That(runtime.History, Has.Count.EqualTo(1));
            Assert.That(runtime.Cooldowns, Is.Empty);
            Assert.That(SEntMan.HasComponent<MartialPendingComponent>(SPlayer), Is.False);
        });
    }

    [Test]
    public async Task HistoryKeepsOnlyConfiguredLastFourActions()
    {
        await Server.WaitPost(() =>
        {
            SEntMan.System<MartialGrantSystem>().GrantPermanent(SPlayer, "SunriseReviewHistoryArt", false);
            for (var i = 0; i < 5; i++)
                RaiseInput(i + 1, SPlayer, MartialInput.Harm, SGameTiming.CurTime + TimeSpan.FromMilliseconds(i));
        });

        await Server.WaitAssertion(() =>
        {
            var history = SEntMan.GetComponent<MartialRuntimeComponent>(SPlayer).History;
            Assert.That(history, Has.Count.EqualTo(4));
            Assert.That(history[0].ActionId, Is.EqualTo(2));
        });
    }

    [Test]
    public async Task IndividualCooldownOutlastsGroupCooldown()
    {
        await Server.WaitPost(() =>
        {
            SEntMan.System<MartialGrantSystem>().GrantPermanent(SPlayer, "SunriseReviewPolicies", false);
            SEntMan.EnsureComponent<TestListenerComponent>(SPlayer);
            var start = SGameTiming.CurTime;
            RaiseInput(1, SPlayer, MartialInput.Harm, start);
            RaiseInput(2, SPlayer, MartialInput.Hug, start + TimeSpan.FromSeconds(1));
            RaiseInput(3, SPlayer, MartialInput.Hug, start + TimeSpan.FromSeconds(2));
            RaiseInput(4, SPlayer, MartialInput.Harm, start + TimeSpan.FromSeconds(3));
            RaiseInput(5, SPlayer, MartialInput.Harm, start + TimeSpan.FromSeconds(10));
        });
        await Server.WaitAssertion(() => Assert.That(GetEvents<MartialMoveMatchedEvent>(SPlayer)
            .Select(ev => ev.Context.ActionId), Is.EqualTo(new long[] { 1, 3, 5 })));
    }

    [TestCase(MartialInput.Harm, 1)]
    [TestCase(MartialInput.Hug, 2)]
    [TestCase(MartialInput.SelfDisarm, 0)]
    public async Task ConsumePreservesExpectedPrefix(MartialInput action, int remaining)
    {
        await Server.WaitPost(() =>
        {
            SEntMan.System<MartialGrantSystem>().GrantPermanent(SPlayer, "SunriseReviewPolicies", false);
            SEntMan.EnsureComponent<TestListenerComponent>(SPlayer);
            RaiseInput(1, SPlayer, MartialInput.Disarm, SGameTiming.CurTime);
            RaiseInput(2, SPlayer, action, SGameTiming.CurTime);
        });
        await Server.WaitAssertion(() =>
        {
            Assert.That(GetEvents<MartialMoveMatchedEvent>(SPlayer).Single().Context.ActionId, Is.EqualTo(2));
            var history = SEntMan.GetComponent<MartialRuntimeComponent>(SPlayer).History;
            Assert.That(history.Select(step => step.ActionId), Is.EqualTo(new long[] { 1, 2 }.Take(remaining)));
        });
    }

    [Test]
    public async Task ChangingStyleClearsPendingAndHistory()
    {
        await Server.WaitPost(() =>
        {
            var grants = SEntMan.System<MartialGrantSystem>();
            grants.GrantPermanent(SPlayer, "SunriseReviewWaitArt", false);
            RaiseInput(1, SPlayer, MartialInput.Disarm, SGameTiming.CurTime);
            RaiseInput(2, SPlayer, MartialInput.Harm, SGameTiming.CurTime);
        });
        await Server.WaitAssertion(() => Assert.That(SEntMan.HasComponent<MartialPendingComponent>(SPlayer), Is.True));
        await Server.WaitPost(() =>
            SEntMan.System<MartialGrantSystem>().GrantPermanent(SPlayer, "SunriseReviewPolicies", false));
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<MartialKnowledgeComponent>(SPlayer).Active?.Id, Is.EqualTo("SunriseReviewPolicies"));
            Assert.That(SEntMan.HasComponent<MartialPendingComponent>(SPlayer), Is.False);
            Assert.That(SEntMan.GetComponent<MartialRuntimeComponent>(SPlayer).History, Is.Empty);
        });
    }

    [Test]
    public async Task OnlyGrabOwnerCanMatchHeldMove()
    {
        var target = ToServer(await SpawnTarget("MobHuman"));
        var holder = await SpawnEntity("MobHuman", ToServer(TargetCoords).Offset(new System.Numerics.Vector2(0.6f, 0)));
        await Server.WaitPost(() =>
        {
            foreach (var actor in new[] { holder, SPlayer })
            {
                SEntMan.System<MartialGrantSystem>().GrantPermanent(actor, "SunriseReviewPolicies", false);
                SEntMan.EnsureComponent<TestListenerComponent>(actor);
            }
            SEntMan.System<SharedCombatModeSystem>().SetInCombatMode(holder, true);
            var grab = new SunriseGrabInputEvent(target);
            SEntMan.EventBus.RaiseLocalEvent(holder, ref grab);
            var other = new MartialInputEvent(Input(2, SPlayer, target, MartialInput.Grab, SGameTiming.CurTime)
                with { Stage = SunriseGrabStage.Soft });
            SEntMan.EventBus.RaiseLocalEvent(SPlayer, ref other);
        });
        await Server.WaitAssertion(() =>
        {
            var move = GetEvents<MartialMoveMatchedEvent>(holder).Single();
            Assert.That(move.Move.ID, Is.EqualTo("SunriseReviewHeld"));
            Assert.That(GetEvents<MartialMoveMatchedEvent>(SPlayer), Is.Empty);
        });
    }

    [TestCase("SunriseReviewDeadArt", false, 0)]
    [TestCase("SunriseReviewDeadArt", true, 0)]
    [TestCase("SunriseReviewKeepSeries", false, 1)]
    [TestCase("SunriseReviewKeepSeries", true, 1)]
    public async Task DeathRespectsResetPolicy(string style, bool throughCritical, int remaining)
    {
        var target = ToServer(await SpawnTarget("MobHuman"));
        await Server.WaitAssertion(() =>
        {
            SEntMan.System<MartialGrantSystem>().GrantPermanent(SPlayer, style, false);
            RaiseInput(1, target, MartialInput.Hug, SGameTiming.CurTime);
            var history = SEntMan.GetComponent<MartialRuntimeComponent>(SPlayer).History;
            Assert.That(history, Has.Count.EqualTo(1));
            var mobs = SEntMan.System<MobStateSystem>();
            if (throughCritical)
                mobs.ChangeMobState(SPlayer, MobState.Critical);
            mobs.ChangeMobState(SPlayer, MobState.Dead);
            mobs.ChangeMobState(SPlayer, MobState.Alive);
            Assert.That(history, Has.Count.EqualTo(remaining));
        });
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task RevivalCannotReuseAnExpiredOrForeignSeries(bool changeStyle)
    {
        var target = ToServer(await SpawnTarget("MobHuman"));
        await Server.WaitAssertion(() =>
        {
            var grants = SEntMan.System<MartialGrantSystem>();
            grants.GrantPermanent(SPlayer, "SunriseReviewKeepSeries", false);
            var now = SGameTiming.CurTime;
            RaiseInput(1, target, MartialInput.Hug, now);
            var runtime = SEntMan.GetComponent<MartialRuntimeComponent>(SPlayer);
            Assert.That(runtime.History, Has.Count.EqualTo(1));

            var mobs = SEntMan.System<MobStateSystem>();
            mobs.ChangeMobState(SPlayer, MobState.Dead);
            if (changeStyle)
                grants.GrantPermanent(SPlayer, "SunriseReviewPolicies", false);
            mobs.ChangeMobState(SPlayer, MobState.Alive);
            Assert.That(runtime.SuspendedStyle, Is.Null);
            if (changeStyle)
            {
                Assert.That(runtime.History, Is.Empty);
                return;
            }

            RaiseInput(2, target, MartialInput.Hug, now + TimeSpan.FromSeconds(5));
            Assert.That(runtime.History.Single().ActionId, Is.EqualTo(2));
        });
    }

    [TestCase("SunriseReviewDeadArt")]
    [TestCase("SunriseReviewKeepSeries")]
    public async Task ExplicitDeadConditionRequiresDeadTarget(string style)
    {
        var target = ToServer(await SpawnTarget("MobHuman"));
        await Server.WaitPost(() =>
        {
            SEntMan.System<MartialGrantSystem>().GrantPermanent(SPlayer, style, false);
            SEntMan.EnsureComponent<TestListenerComponent>(SPlayer);
            RaiseInput(1, target, MartialInput.Hug, SGameTiming.CurTime);
            SEntMan.System<MobStateSystem>().ChangeMobState(target, MobState.Dead);
            RaiseInput(2, target, MartialInput.Hug, SGameTiming.CurTime);
        });
        await Server.WaitAssertion(() => Assert.That(GetEvents<MartialMoveMatchedEvent>(SPlayer)
            .Single().Context.ActionId, Is.EqualTo(2)));
    }

    [Test]
    public async Task PausePreservesDeadlineAndHistory()
    {
        var target = ToServer(await SpawnTarget("MobHuman"));
        var metadata = SEntMan.System<MetaDataSystem>();
        PendingMartialMove before = default;
        TimeSpan start = default;
        await Server.WaitPost(() =>
        {
            SEntMan.System<MartialGrantSystem>().GrantPermanent(SPlayer, "SunriseReviewWaitArt", false);
            SEntMan.EnsureComponent<TestListenerComponent>(SPlayer);
            start = SGameTiming.CurTime;
            RaiseInput(1, target, MartialInput.Disarm, start);
            RaiseInput(2, target, MartialInput.Harm, start);
            before = SEntMan.GetComponent<MartialPendingComponent>(SPlayer).Pending;
            metadata.SetEntityPaused(SPlayer, true);
        });
        await RunTicks(100);
        await Server.WaitPost(() => metadata.SetEntityPaused(SPlayer, false));
        await Server.WaitAssertion(() =>
        {
            var pending = SEntMan.GetComponent<MartialPendingComponent>(SPlayer).Pending;
            var history = SEntMan.GetComponent<MartialRuntimeComponent>(SPlayer).History;
            Assert.That(pending.Deadline, Is.GreaterThan(before.Deadline));
            Assert.That(history[0].Time - start, Is.EqualTo(pending.Deadline - before.Deadline));
            Assert.That(GetEvents<MartialMoveMatchedEvent>(SPlayer), Is.Empty);
        });
        await RunTicks(100);
        await Server.WaitAssertion(() =>
        {
            Assert.That(GetEvents<MartialMoveMatchedEvent>(SPlayer).Single().Move.ID, Is.EqualTo(WaitPairMove));
        });
    }

    private void RaiseInput(long id, EntityUid? target, MartialInput kind, TimeSpan time)
    {
        var input = new MartialInputEvent(Input(id, SPlayer, target, kind, time));
        SEntMan.EventBus.RaiseLocalEvent(SPlayer, ref input);
    }

    private static MartialActionContext Input(long id, EntityUid user, EntityUid? target, MartialInput kind,
        TimeSpan time)
        => new(id, time, user, target, user, kind, MartialTrigger.UnarmedHit, default, null, null, null, false, false);
}
