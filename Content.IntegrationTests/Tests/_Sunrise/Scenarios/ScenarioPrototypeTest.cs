#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Client.Access.UI;
using Content.Client.UserInterface.ControlExtensions;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server._Sunrise.Scenarios;
using Content.Server.GameTicking.Presets;
using Content.Server.Station.Components;
using Content.Shared._Sunrise.Scenarios;
using Content.Shared._Sunrise.SunriseCCVars;
using Content.Shared.GameTicking.Components;
using Content.Shared.Maps;
using Content.Shared.Roles;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Sunrise.Scenarios;

/// <summary>
/// Фильтр ролей сценария и связи между его прототипами, которые не проверяет YAML-линтер.
/// </summary>
[TestOf(typeof(ScenarioPrototype))]
public sealed class ScenarioPrototypeTest : GameTest
{
    private const string OrdinaryScenario = "SunriseStation";
    private const string JobsScenario = "SunriseTestScenarioJobs";

    private static readonly ProtoId<DepartmentPrototype> Department = "Engineering";
    private static readonly ProtoId<JobPrototype> DepartmentJob = "StationEngineer";
    private static readonly ProtoId<JobPrototype> ExcludedJob = "AtmosphericTechnician";
    private static readonly ProtoId<JobPrototype> ExtraJob = "Janitor";
    private static readonly ProtoId<JobPrototype> ExclusiveJob = "Visitor";

    /// <summary>
    /// Особая роль Лаваленда, которую тестовый сценарий взял и себе.
    /// </summary>
    private static readonly ProtoId<JobPrototype> SharedJob = "SunriseExpeditionLeader";

    private static readonly ProtoId<JobPrototype> OrdinaryJob = "Captain";

    [TestPrototypes]
    private static readonly string Prototypes = $@"
- type: scenario
  id: {JobsScenario}
  name: job-name-chaplain
  description: job-description-chaplain
  votable: false
  departments: [ {Department} ]
  jobs: [ {ExtraJob}, {SharedJob} ]
  excludedJobs: [ {ExcludedJob} ]
  exclusiveJobs: [ {ExclusiveJob} ]
";

    [Test]
    [RunOnSide(Side.Server)]
    public void ScenarioFiltersJobs()
    {
        var scenario = SProtoMan.Index<ScenarioPrototype>(JobsScenario);
        var ordinary = SProtoMan.Index(ScenarioPrototype.OrdinaryStation);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(scenario.AllowsJob(DepartmentJob, SProtoMan), Is.True);
            Assert.That(scenario.AllowsJob(ExtraJob, SProtoMan), Is.True);
            Assert.That(scenario.AllowsJob(ExclusiveJob, SProtoMan), Is.True);
            Assert.That(scenario.AllowsJob(SharedJob, SProtoMan), Is.True);
            Assert.That(scenario.AllowsJob(ExcludedJob, SProtoMan), Is.False);
            Assert.That(scenario.AllowsJob(OrdinaryJob, SProtoMan), Is.False);

            Assert.That(ordinary.AllowsJob(OrdinaryJob, SProtoMan), Is.True);
            Assert.That(ordinary.AllowsJob(ExclusiveJob, SProtoMan), Is.False);
            Assert.That(ordinary.AllowsJob(SharedJob, SProtoMan), Is.False);
        }
    }

    [TestCase(JobsScenario, true)]
    [TestCase(OrdinaryScenario, false)]
    public async Task IdConsoleHidesOnlyForeignJobs(string scenario, bool offersSpecialJobs)
    {
        // О сценарии раунда клиент узнаёт только из этой переменной.
        await OverrideCVar(Side.Server, SunriseCCVars.ScenarioCurrent, scenario);

        await Client.WaitAssertion(() =>
        {
            var window = new IdCardConsoleWindow(null!, CProtoMan, []);
            var jobs = window.FindControl<OptionButton>("JobPresetOptionButton")
                .OptionsScroll
                .GetControlOfType<Button>()
                .Select(button => button.Text)
                .ToArray();

            using (Assert.EnterMultipleScope())
            {
                Assert.That(jobs.Contains(GetClientName(ExclusiveJob)), Is.EqualTo(offersSpecialJobs));
                Assert.That(jobs.Contains(GetClientName(SharedJob)), Is.EqualTo(offersSpecialJobs));

                // Роль, которую сценарий исключил сам, консоль предлагает и в нём.
                Assert.That(jobs, Does.Contain(GetClientName(ExcludedJob)));
                Assert.That(jobs, Does.Contain(GetClientName(OrdinaryJob)));
            }
        });
    }

    [Test]
    [RunOnSide(Side.Server)]
    public void EverySpecialScenarioHasRoundSettings()
    {
        // Настройки связаны со сценарием только совпадением ID, и опечатку в нём никто не заметит.
        var scenarios = GetPrototypes<ScenarioPrototype>()
            .Select(scenario => scenario.ID)
            .Where(id => id != ScenarioPrototype.OrdinaryStation.Id);
        var rounds = GetPrototypes<ScenarioRoundPrototype>().Select(round => round.ID);

        Assert.That(rounds, Is.EquivalentTo(scenarios));
    }

    [Test]
    [RunOnSide(Side.Server)]
    public void MapsFitTheirScenario()
    {
        using (Assert.EnterMultipleScope())
        {
            foreach (var round in GetPrototypes<ScenarioRoundPrototype>())
            {
                if (round.MapPool is not { } mapPool)
                    continue;

                var scenario = SProtoMan.Index<ScenarioPrototype>(round.ID);
                var maps = SProtoMan.Index(mapPool).Maps.Select(map => SProtoMan.Index(map)).ToArray();
                var players = round.MinPlayers ?? 0;

                Assert.That(
                    maps.Any(map => map.MinPlayers <= players && map.MaxPlayers >= players),
                    $"{mapPool} has no map for {players} players, although {round.ID} allows them.");

                // Голосование за карту хранит варианты по названиям и падает на повторе.
                Assert.That(maps.Select(map => map.MapName), Is.Unique, $"{mapPool} repeats a map name.");

                foreach (var map in maps)
                {
                    foreach (var job in GetJobs(map))
                    {
                        Assert.That(
                            scenario.AllowsJob(job, SProtoMan),
                            $"{map.ID} offers {job}, which {round.ID} hides.");
                    }
                }
            }
        }
    }

    [Test]
    [RunOnSide(Side.Server)]
    public void PresetsFitTheirScenario()
    {
        using (Assert.EnterMultipleScope())
        {
            foreach (var round in GetPrototypes<ScenarioRoundPrototype>())
            {
                if (round.PresetPool is { } presetPool)
                {
                    Assert.That(
                        round.DefaultPreset,
                        Is.Not.Null,
                        $"Without a vote {round.ID} gets a preset of the server.");

                    foreach (var presetId in SProtoMan.Index(presetPool).Presets.Keys)
                    {
                        Assert.That(
                            SProtoMan.TryIndex<GamePresetPrototype>(presetId, out var preset) && preset.ShowInVote,
                            $"{presetId} from {presetPool} never appears in the vote.");
                    }
                }

                // Правило сценария есть в каждом режиме: отменив один, оно отменит и все запасные.
                foreach (var ruleId in round.Rules)
                {
                    Assert.That(NeverCancelsStart(ruleId), $"{ruleId} can cancel every preset of {round.ID}.");
                }

                // Режимы пробуют по очереди, поэтому последний обязан начинаться при любом числе игроков.
                var lastPreset = round.FallbackPresets.Count > 0 ? round.FallbackPresets[^1] : round.DefaultPreset;
                if (lastPreset is { } lastPresetId)
                {
                    Assert.That(
                        SProtoMan.Index(lastPresetId).Rules.All(NeverCancelsStart),
                        $"{lastPresetId} is the last preset of {round.ID}, but it can fail to start.");
                }
            }
        }
    }

    private string GetClientName(ProtoId<JobPrototype> job)
    {
        return CProtoMan.Index(job).LocalizedName;
    }

    private IEnumerable<T> GetPrototypes<T>() where T : class, IPrototype
    {
        return SProtoMan.EnumeratePrototypes<T>().Where(prototype => !Pair.IsTestPrototype(prototype));
    }

    private bool NeverCancelsStart(EntProtoId ruleId)
    {
        return SProtoMan.Index(ruleId).TryComp<GameRuleComponent>(out var rule, SEntMan.ComponentFactory) &&
               (!rule.CancelPresetOnTooFewPlayers || rule is { MinPlayers: 0, MinCommandStaff: 0 });
    }

    private IEnumerable<ProtoId<JobPrototype>> GetJobs(GameMapPrototype map)
    {
        foreach (var station in map.Stations.Values)
        {
            var overrides = station.StationComponentOverrides;
            if (!overrides.TryGetComponent<StationJobsComponent>(SEntMan.ComponentFactory, out var jobs))
                continue;

            foreach (var (job, _) in jobs.SetupAvailableJobs)
            {
                yield return job;
            }
        }
    }
}
