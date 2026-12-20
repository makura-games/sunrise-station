using System.Globalization;
using System.Linq;
using Content.Server._Sunrise.ClockworkCult;
using Content.Server._Sunrise.ClockworkCult.GameRule;
using Content.Server._Sunrise.ClockworkCult.Objectives;
using Content.Server.GameTicking;
using Content.Shared._Sunrise.ClockworkCult;
using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared.Mind;
using Content.Shared.Objectives.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Sunrise.ClockworkCult;

[TestFixture]
public sealed class ClockworkObjectivesTest
{
    private static readonly EntProtoId ClockworkRule = "ClockworkCult";

    [TestCase("en-US", "Gather power for Ratvar", "Defend the Ark of the Clockwork Justiciar")]
    [TestCase("ru-RU", "Накопите энергию для Ратвара", "Защитите Ковчег Правосудия")]
    public async Task ObjectivesFollowTheMindAndUseItsRule(string language, string expectedPowerName, string expectedArkTitle)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var ticker = server.System<GameTicker>();
        var minds = server.System<SharedMindSystem>();
        var cultists = server.System<ClockworkCultistSystem>();
        var objectives = server.System<SharedObjectivesSystem>();
        var clockworkObjectives = server.System<ClockworkObjectiveSystem>();
        var map = await pair.CreateTestMap();
        var loc = server.ResolveDependency<ILocalizationManager>();

        await server.WaitAssertion(() =>
        {
            var previousCulture = loc.DefaultCulture!;
            var culture = CultureInfo.GetCultureInfo(language);
            var changedCulture = !previousCulture.Equals(culture);
            if (changedCulture)
            {
                loc.SetCulture(culture);
                loc.ReloadLocalizations();
            }

            try
            {
                var first = ticker.AddGameRule(ClockworkRule);
                var second = ticker.AddGameRule(ClockworkRule);
                ticker.StartGameRule(first);
                ticker.StartGameRule(second);
                var firstRule = em.GetComponent<ClockworkCultRuleComponent>(first);
                var secondRule = em.GetComponent<ClockworkCultRuleComponent>(second);
                var body = em.SpawnEntity("MobHuman", map.GridCoords);
                Assert.That(cultists.TryConvertCultist(body, giveConversionItem: false, rule: secondRule), Is.True);

                var (mindId, mind) = minds.CreateMind(null, "Clockwork test");
                minds.TransferTo(mindId, body);
                var original = mind.Objectives.ToArray();
                Assert.That(original, Has.Length.EqualTo(6));
                var power = original.Single(uid => em.GetComponent<MetaDataComponent>(uid).EntityPrototype?.ID ==
                    "SunriseClockworkPowerObjective");
                firstRule.PowerGoalReached = true;
                secondRule.PowerGoal = 100;
                secondRule.ClockworkPower = 25;
                var powerInfo = objectives.GetInfo(power, mindId, mind);
                Assert.That(powerInfo?.Progress, Is.EqualTo(0.25f));
                var powerName = loc.GetString("ent-SunriseClockworkPowerObjective");
                Assert.That(powerName, Is.EqualTo(expectedPowerName));
                Assert.That(powerInfo?.Title, Is.EqualTo(loc.GetString("clockwork-objective-progress",
                    ("objective", powerName), ("current", 25), ("target", 100))));
                Assert.That(powerInfo?.Description, Is.EqualTo(loc.GetString("ent-SunriseClockworkPowerObjective.desc")));

                secondRule.PowerGoalReached = true;
                secondRule.Stage = ClockworkCultStage.NeedHeart;
                secondRule.ClockworkPower = 0;
                var completedPower = objectives.GetInfo(power, mindId, mind);
                Assert.That(completedPower?.Progress, Is.EqualTo(1f));
                Assert.That(completedPower?.Title, Is.EqualTo(loc.GetString("clockwork-objective-progress",
                    ("objective", powerName), ("current", 100), ("target", 100))));

                var ratvar = original.Single(uid => em.GetComponent<MetaDataComponent>(uid).EntityPrototype?.ID ==
                    "SunriseClockworkRatvarObjective");
                Assert.That(objectives.GetInfo(ratvar, mindId, mind)?.Title,
                    Is.EqualTo(loc.GetString("ent-SunriseClockworkRatvarObjective")));
                secondRule.Stage = ClockworkCultStage.SummoningArk;
                Assert.That(objectives.GetInfo(ratvar, mindId, mind)?.Title,
                    Is.EqualTo(expectedArkTitle));
                secondRule.Stage = ClockworkCultStage.HasRisen;
                Assert.That(objectives.GetInfo(ratvar, mindId, mind)?.Title,
                    Is.EqualTo(loc.GetString("clockwork-objective-ratvar-risen")));
                Assert.That(objectives.GetInfo(ratvar, mindId, mind)?.Progress, Is.Zero);
                secondRule.Stage = ClockworkCultStage.HasFallen;
                Assert.That(objectives.GetInfo(ratvar, mindId, mind)?.Progress, Is.Zero);
                Assert.That(objectives.GetInfo(ratvar, mindId, mind)?.Title,
                    Is.EqualTo(loc.GetString("clockwork-objective-ratvar-fallen")));
                var rules = server.System<ClockworkCultRuleSystem>();
                Assert.That(rules.GetStudyVeilReport(secondRule), Is.EqualTo(loc.GetString("clockwork-study-stage-fallen")));
                secondRule.Stage = ClockworkCultStage.HasRisen;
                secondRule.VictorySecured = true;
                Assert.That(objectives.GetInfo(ratvar, mindId, mind)?.Progress, Is.EqualTo(1f));
                Assert.That(objectives.GetInfo(ratvar, mindId, mind)?.Title,
                    Is.EqualTo(loc.GetString("clockwork-objective-ratvar-wave")));
                Assert.That(rules.GetStudyVeilReport(secondRule), Is.EqualTo(loc.GetString("clockwork-study-wave")));

                var golem = em.SpawnEntity("SunriseMobClockworkGolem", map.GridCoords);
                minds.TransferTo(mindId, golem);
                clockworkObjectives.Bind(golem);
                Assert.That(mind.Objectives, Is.EqualTo(original));

                Assert.That(cultists.TryDeconvertCultist(golem, silent: true), Is.True);
                Assert.That(mind.Objectives, Is.Empty);

                var (lateMindId, lateMind) = minds.CreateMind(null, "Late Clockwork test");
                var lateBody = em.SpawnEntity("MobHuman", map.GridCoords);
                minds.TransferTo(lateMindId, lateBody);
                var defaultRule = server.System<ClockworkCultRuleSystem>().GetRule();
                Assert.That(cultists.TryConvertCultist(lateBody, giveConversionItem: false), Is.True);
                var binding = em.GetComponent<ClockworkCultistComponent>(lateBody).ObjectiveRule;
                Assert.That(binding, Is.Not.Null);
                Assert.That(em.GetComponent<ClockworkCultRuleComponent>(binding!.Value), Is.SameAs(defaultRule));
                Assert.That(lateMind.Objectives, Has.Count.EqualTo(6));

                em.DeleteEntity(map.MapUid);
                em.DeleteEntity(second);
                em.DeleteEntity(first);
            }
            finally
            {
                if (changedCulture)
                {
                    loc.DefaultCulture = previousCulture;
                    loc.ReloadLocalizations();
                }
            }
        });

        await pair.CleanReturnAsync();
    }
}
