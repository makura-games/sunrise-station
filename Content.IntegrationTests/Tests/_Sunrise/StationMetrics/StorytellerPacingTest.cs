using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.Server._Sunrise.Storyteller.Components;
using Content.Server._Sunrise.Storyteller.Systems;
using Content.Server.GameTicking;
using Content.Shared.CCVar;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;
using Robust.UnitTesting.Pool;

namespace Content.IntegrationTests.Tests._Sunrise.StationMetrics;

[TestFixture]
[TestOf(typeof(StorytellerSystem))]
public sealed class StorytellerPacingTest : GameTest
{
    private static readonly EntProtoId InsaneRule = "StorytellerInsaneRule";

    public override PoolSettings PoolSettings => new() { Connected = false, Dirty = true };

    /// <summary>
    /// Каждый тип Рассказчика проходит оценку станции во всех фазах без ошибок.
    /// </summary>
    [TestCase("StorytellerCalmRule")]
    [TestCase("StorytellerInsaneRule")]
    public async Task EvaluatesStationInEveryPhase(string ruleId)
    {
        Server.CfgMan.SetCVar(CCVars.EventsEnabled, true);
        var ticker = Server.System<GameTicker>();
        EntityUid rule = default;
        await Server.WaitPost(() => ticker.StartGameRule(ruleId, out rule));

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
}
