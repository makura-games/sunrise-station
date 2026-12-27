using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.Server._Sunrise.StationMetrics;
using Content.Server._Sunrise.Storyteller.Components;
using Content.Server._Sunrise.Storyteller.Systems;
using Content.Server.GameTicking;
using Content.Server.GameTicking.Rules.Components;
using Content.Server.StationEvents.Components;
using Content.Shared._Sunrise.Storyteller.Prototypes;
using Content.Shared._Sunrise.SunriseCCVars;
using Content.Shared.CCVar;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;
using Robust.UnitTesting.Pool;

namespace Content.IntegrationTests.Tests._Sunrise.StationMetrics;

[TestFixture]
[TestOf(typeof(StorytellerSystem))]
public sealed class StorytellerPacingTest : GameTest
{
    [TestPrototypes]
    private const string Prototypes = """
        - type: weightedRandom
          id: SunriseTestStorytellerWeights
          weights:
            ExtraLowPop: 1

        - type: entity
          parent: StorytellerClassicRule
          id: SunriseTestClassicSecret
          components:
          - type: StorytellerRule
            roundstartSecretChance: 1
        """;

    private static readonly EntProtoId Revolution = "Revolutionary";
    private static readonly EntProtoId ClassicSecret = "SunriseTestClassicSecret";
    private static readonly EntProtoId Secret = "Secret";
    private static readonly EntProtoId Variation = "BasicRoundstartVariation";
    private static readonly EntProtoId InsaneRule = "StorytellerInsaneRule";

    public override PoolSettings PoolSettings => new() { Connected = false, Dirty = true };

    /// <summary>
    /// Каждый тип Рассказчика проходит оценку станции во всех фазах без ошибок.
    /// </summary>
    [TestCase("StorytellerClassicRule")]
    [TestCase("StorytellerCalmRule")]
    [TestCase("StorytellerInsaneRule")]
    public async Task EvaluatesStationInEveryPhase(string ruleId)
    {
        Server.CfgMan.SetCVar(CCVars.EventsEnabled, true);
        var ticker = Server.System<GameTicker>();
        EntityUid rule = default;
        Server.CfgMan.SetCVar(CCVars.SecretWeightPrototype, "SunriseTestStorytellerWeights");
        await Server.WaitAssertion(() =>
        {
            ticker.StartGameRule(ruleId, out rule);
            var comp = SEntMan.GetComponent<StorytellerRuleComponent>(rule);
            var type = Server.ProtoMan.Index<StorytellerTypePrototype>(comp.StorytellerType.ToString());
            var duration = (comp.StateTransitionTime - comp.LastAnyEventTime).TotalMinutes;
            Assert.That(duration, Is.InRange((double) type.RelaxationMinMinutes * type.DurationMultiplier,
                (double) type.RelaxationMaxMinutes * type.DurationMultiplier));
        });

        foreach (var state in Enum.GetValues<StorytellerPacingState>())
        {
            // Повторы нужны, потому что запуск событий зависит от случайного броска.
            for (var i = 0; i < 10; i++)
            {
                await Server.WaitPost(() =>
                {
                    var comp = SEntMan.GetComponent<StorytellerRuleComponent>(rule);
                    comp.PacingState = state;
                    comp.StateTransitionTime = TimeSpan.MaxValue;
                    comp.NextCheckTime = TimeSpan.Zero;
                    comp.LastAnyEventTime = TimeSpan.FromHours(-1);
                    comp.LastMajorEventTime = TimeSpan.FromHours(-1);
                    comp.MajorCalmPending = true;
                    comp.NextMajorCalmTime = TimeSpan.Zero;
                });
                await Pair.RunTicksSync(1);
            }
        }

        await Server.WaitAssertion(() =>
        {
            var comp = SEntMan.GetComponent<StorytellerRuleComponent>(rule);
            Assert.That(comp.NextCheckTime, Is.GreaterThan(TimeSpan.Zero));
        });
    }

    /// <summary>
    /// MajorCalm закрывает слот цикла и не тратит общий бюджет, в отличие от MinorCalm.
    /// </summary>
    [Test]
    public async Task MajorCalmUsesSlotInsteadOfBudget()
    {
        var ticker = Server.System<GameTicker>();
        var storyteller = Server.System<StorytellerSystem>();

        await Server.WaitAssertion(() =>
        {
            ticker.StartGameRule(InsaneRule, out var rule);
            var comp = SEntMan.GetComponent<StorytellerRuleComponent>(rule);
            comp.ThreatBudget = 100f;
            comp.MajorCalmPending = true;

            Assert.That(storyteller.ForceTriggerEvent("GreytideVirus"), Is.True);
            Assert.That(comp.MajorCalmPending, Is.False);
            Assert.That(comp.ThreatBudget, Is.EqualTo(100f));

            Assert.That(storyteller.ForceTriggerEvent("ClericalError"), Is.True);
            Assert.That(comp.ThreatBudget, Is.EqualTo(85f));
            Assert.That(comp.EventHistory.Last(), Is.EqualTo("ClericalError"));
        });
    }

    [Test]
    public async Task SecretSkipsDuplicateRulesOnlyWhileStorytellerIsAdded()
    {
        var ticker = Server.System<GameTicker>();
        Server.CfgMan.SetCVar(CCVars.SecretWeightPrototype, "SunriseTestStorytellerWeights");
        await Server.WaitAssertion(() =>
        {
            var storyteller = ticker.AddGameRule(ClassicSecret);
            ticker.AddGameRule(Variation);
            Assert.That(ticker.IsGameRuleAdded<SecretRuleComponent>(), Is.True);
            Assert.That(ticker.GetAddedGameRules<RoundstartStationVariationRuleComponent>().Count(), Is.EqualTo(1));
            Assert.That(ticker.IsGameRuleAdded<BasicStationEventSchedulerComponent>(), Is.False);

            ticker.EndGameRule(storyteller);
            ticker.AddGameRule(Secret);
            Assert.That(ticker.GetAddedGameRules<RoundstartStationVariationRuleComponent>().Count(), Is.EqualTo(2));
            Assert.That(ticker.IsGameRuleAdded<BasicStationEventSchedulerComponent>(), Is.True);
        });
    }

    [Test]
    public async Task RecommendationsRespectLimitsAndPacing()
    {
        var storyteller = Server.System<StorytellerSystem>();
        var ticker = Server.System<GameTicker>();
        await Server.WaitAssertion(() =>
        {
            Server.CfgMan.SetCVar(SunriseCCVars.IgnorePresetPlayerLimits, false);
            ticker.StartGameRule(InsaneRule, out var uid);
            var comp = SEntMan.GetComponent<StorytellerRuleComponent>(uid);
            var snapshot = new StationMetricsSnapshot { TotalPlayers = 44, StationStrength = 100 };
            comp.PacingState = StorytellerPacingState.Peak;
            comp.MajorThreatBudget = 150;
            var proto = Server.ProtoMan.Index<EntityPrototype>(Revolution.Id);
            var meta = Server.ProtoMan.Index<StorytellerMetadataPrototype>(Revolution.Id);
            bool Allowed() => storyteller.CanRecommendEvent(comp, snapshot, proto, meta);

            comp.LastAnyEventTime = TimeSpan.FromHours(-1);
            comp.LastMajorEventTime = TimeSpan.FromHours(-1);
            Assert.That(Allowed(), Is.False);
            Server.CfgMan.SetCVar(SunriseCCVars.IgnorePresetPlayerLimits, true);
            Assert.That(Allowed(), Is.True);
            Server.CfgMan.SetCVar(SunriseCCVars.IgnorePresetPlayerLimits, false);
            snapshot.TotalPlayers = 45;
            Assert.That(Allowed(), Is.True);
            snapshot.StationStrength = 0;
            Assert.That(Allowed(), Is.False);
            snapshot.StationStrength = 100;
            comp.CrewStress = 100;
            Assert.That(Allowed(), Is.False);
            comp.CrewStress = 0;
            comp.MajorThreatBudget--;
            Assert.That(Allowed(), Is.False);
            comp.MajorThreatBudget++;
            comp.PacingState = StorytellerPacingState.BuildUp;
            Assert.That(Allowed(), Is.False);
            comp.PacingState = StorytellerPacingState.Peak;
            comp.StorytellerType = StorytellerType.Calm;
            Assert.That(Allowed(), Is.False);
            comp.StorytellerType = StorytellerType.Insane;
            comp.LastMajorEventTime = TimeSpan.Zero;
            Assert.That(Allowed(), Is.False);
        });
    }
}
