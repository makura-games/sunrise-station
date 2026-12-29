#nullable enable
using System.Linq;
using Content.IntegrationTests.Tests.Helpers;
using Content.IntegrationTests.Tests.Interaction;
using Content.Server._Sunrise.Combat.MartialArts.Components;
using Content.Server._Sunrise.Combat.MartialArts.Systems;
using Content.Shared._Sunrise.Combat;
using Content.Shared._Sunrise.Combat.MartialArts.Conditions;
using Content.Shared._Sunrise.Combat.MartialArts.Events;
using Content.Shared._Sunrise.Combat.MartialArts.Prototypes;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._Sunrise.Combat;

public sealed class MartialComboTest : InteractionTest
{
    private const string WaitPairMove = "SunriseReviewWaitPair";
    private const string LongMove = "SunriseReviewLong";
    private const string OverlapMove = "SunriseReviewOverlap";
    private const string DoubleDisarmMove = "SunriseReviewDoubleDisarm";
    private const string TargetChangeArt = "SunriseReviewTargetChangeArt";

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

    [TestPrototypes]
    private const string MartialComboPrototypes = """
        - type: sunriseMartialMove
          id: SunriseReviewWaitPair
          sequence: [Disarm, Harm]
          matchMode: WaitForLonger
          waitTime: 1
          priority: 10
          effects: [!type:MartialKnockdown { duration: 1 }]

        - type: sunriseMartialMove
          id: SunriseReviewLong
          sequence: [Disarm, Harm, Hug]
          priority: 20
          effects: [!type:MartialKnockdown { duration: 1 }]

        - type: sunriseMartialMove
          id: SunriseReviewOverlap
          sequence: [Harm, Hug]
          priority: 100
          effects: [!type:MartialKnockdown { duration: 1 }]

        - type: sunriseMartialMove
          id: SunriseReviewImpossibleLong
          sequence: [Disarm, Harm, { kind: Hug, minGap: 2 }]
          effects: [!type:MartialKnockdown { duration: 1 }]

        - type: sunriseMartialMove
          id: SunriseReviewDoubleDisarm
          sequence: [Disarm, Disarm]
          effects: [!type:MartialKnockdown { duration: 1 }]

        - type: sunriseMartialMove
          id: SunriseReviewImmediate
          sequence: [SelfDisarm]
          cooldown: 10
          effects: [!type:MartialKnockdown { duration: 1 }]

        - type: sunriseMartialMove
          id: SunriseReviewDeadTarget
          sequence: [Hug]
          effects: [!type:MartialKnockdown { duration: 1 }]

        - type: sunriseMartialArt
          id: SunriseReviewWaitArt
          rules: SunriseBaseRules
          name: sunrise-martial-judo
          moves: [SunriseReviewWaitPair, SunriseReviewLong, SunriseReviewOverlap, SunriseReviewDeadTarget]

        - type: sunriseMartialArt
          id: SunriseReviewImpossibleArt
          rules: SunriseBaseRules
          name: sunrise-martial-judo
          moves: [SunriseReviewWaitPair, SunriseReviewImpossibleLong]

        - type: sunriseMartialArt
          id: SunriseReviewHistoryArt
          rules: SunriseBaseRules
          name: sunrise-martial-judo
          moves: [SunriseReviewImmediate]

        - type: sunriseMartialMove
          id: SunriseReviewTargetChangePair
          sequence: [Disarm, Harm]
          targetPolicy: Any
          matchMode: WaitForLonger
          waitTime: 5
          priority: 10
          effects: [!type:MartialKnockdown { duration: 1 }]

        - type: sunriseMartialMove
          id: SunriseReviewTargetChangeLong
          sequence: [Disarm, Harm, Harm]
          targetPolicy: Any
          priority: 20
          effects: [!type:MartialKnockdown { duration: 1 }]

        - type: sunriseMartialArt
          id: SunriseReviewTargetChangeArt
          rules: SunriseBaseRules
          name: sunrise-martial-judo
          moves: [SunriseReviewTargetChangePair, SunriseReviewTargetChangeLong]
        """;

    protected override string PlayerPrototype => "MobHuman";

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

    [Test]
    public async Task ImpossibleContinuationDoesNotDelayShortMove()
    {
        var target = ToServer(await SpawnTarget("MobHuman"));
        await Server.WaitPost(() =>
        {
            SEntMan.System<MartialGrantSystem>().GrantPermanent(SPlayer, "SunriseReviewImpossibleArt", false);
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

    [Test]
    public async Task WaitForLongerAnyContinuationAllowsTargetChange()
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

        await Server.WaitPost(() => RaiseInput(3, secondTarget, MartialInput.Harm,
            startTime + TimeSpan.FromMilliseconds(200)));
        await Server.WaitAssertion(() =>
        {
            Assert.That(GetEvents<MartialMoveMatchedEvent>(SPlayer).Select(ev => ev.Move.ID),
                Is.EqualTo(new[] { "SunriseReviewTargetChangeLong" }));
            Assert.That(SEntMan.HasComponent<MartialPendingComponent>(SPlayer), Is.False);
        });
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

    private void RaiseInput(long id, EntityUid? target, MartialInput kind, TimeSpan time)
    {
        var input = new MartialInputEvent(Input(id, SPlayer, target, kind, time));
        SEntMan.EventBus.RaiseLocalEvent(SPlayer, ref input);
    }

    private static MartialActionContext Input(long id, EntityUid user, EntityUid? target, MartialInput kind,
        TimeSpan time)
        => new(id, time, user, target, user, kind, MartialTrigger.Combo, default, null, null, null, false, false);
}
