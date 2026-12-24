#nullable enable
using System.Collections.Generic;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Shared._Sunrise.Preferences;
using Content.Shared._Sunrise.Scenarios;
using Content.Shared.Preferences;
using Content.Shared.Roles;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Sunrise.Scenarios;

/// <summary>
/// Приоритеты ролей по сценариям внутри профиля: проверка, сравнение, копирование и наследование.
/// </summary>
[TestOf(typeof(SunriseCharacterProfile))]
public sealed class ScenarioPrioritiesProfileTest : GameTest
{
    private const string Scenario = "SunriseTestProfileScenario";
    private const string OtherScenario = "SunriseTestProfileOtherScenario";

    private static readonly ProtoId<JobPrototype> Passenger = "Passenger";
    private static readonly ProtoId<JobPrototype> Engineer = "StationEngineer";
    private static readonly ProtoId<JobPrototype> Cargo = "CargoTechnician";
    private static readonly ProtoId<JobPrototype> Janitor = "Janitor";

    // Обычная роль, которой нет ни в одном тестовом сценарии.
    private static readonly ProtoId<JobPrototype> Captain = "Captain";

    [TestPrototypes]
    private static readonly string Prototypes = $@"
- type: scenario
  id: {Scenario}
  name: job-name-passenger
  description: job-description-passenger
  votable: false
  jobs: [ {Passenger}, {Engineer}, {Cargo}, {Janitor} ]

- type: scenario
  id: {OtherScenario}
  name: job-name-engineer
  description: job-description-engineer
  votable: false
  jobs: [ {Engineer}, {Cargo} ]
";

    [Test]
    [RunOnSide(Side.Server)]
    public void ValidationDropsForgedPriorities()
    {
        var profile = new HumanoidCharacterProfile()
            .WithScenarioJobPriorities(Scenario, new()
            {
                [Captain] = JobPriority.High,
                ["SunriseTestMissingJob"] = JobPriority.High,
                [Cargo] = JobPriority.Never,
                [Janitor] = (JobPriority) 4,
                [Engineer] = JobPriority.Low,
            })
            .WithScenarioJobPriorities(OtherScenario, new() { [Captain] = JobPriority.High })
            .WithScenarioJobPriorities("SunriseTestMissingScenario", new() { [Engineer] = JobPriority.High })
            .WithScenarioJobPriorities(ScenarioPrototype.OrdinaryStation, new() { [Engineer] = JobPriority.High });

        Validate(profile);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(
                profile.SunriseProfile.ScenarioJobPriorities.Keys,
                Is.EquivalentTo(new ProtoId<ScenarioPrototype>[] { Scenario }));
            Assert.That(
                profile.GetScenarioJobPriorities(Scenario),
                Is.EqualTo(new Dictionary<ProtoId<JobPrototype>, JobPriority> { [Engineer] = JobPriority.Low }));
        }
    }

    [Test]
    [RunOnSide(Side.Server)]
    public void ValidationKeepsSingleHighPriority()
    {
        var profile = new HumanoidCharacterProfile().WithScenarioJobPriorities(Scenario, new()
        {
            [Engineer] = JobPriority.High,
            [Cargo] = JobPriority.High,
            [Janitor] = JobPriority.High,
        });

        Validate(profile);

        Assert.That(
            profile.GetScenarioJobPriorities(Scenario).Values,
            Is.EquivalentTo(new[] { JobPriority.High, JobPriority.Medium, JobPriority.Medium }));
    }

    [Test]
    [RunOnSide(Side.Server)]
    public void ComparisonIgnoresOrderButSeesEveryChange()
    {
        var blank = new HumanoidCharacterProfile();
        var profile = blank.WithScenarioJobPriorities(Scenario, new()
        {
            [Engineer] = JobPriority.High,
            [Cargo] = JobPriority.Low,
        });

        var reordered = blank.WithScenarioJobPriorities(Scenario, new()
        {
            [Cargo] = JobPriority.Low,
            [Engineer] = JobPriority.High,
        });
        var changedPriority = blank.WithScenarioJobPriorities(Scenario, new()
        {
            [Engineer] = JobPriority.High,
            [Cargo] = JobPriority.Medium,
        });
        var changedJob = blank.WithScenarioJobPriorities(Scenario, new()
        {
            [Engineer] = JobPriority.High,
            [Janitor] = JobPriority.Low,
        });
        var changedScenario = blank.WithScenarioJobPriorities(OtherScenario, new()
        {
            [Engineer] = JobPriority.High,
            [Cargo] = JobPriority.Low,
        });

        using (Assert.EnterMultipleScope())
        {
            Assert.That(profile.MemberwiseEquals(reordered), Is.True);
            Assert.That(profile.MemberwiseEquals(changedPriority), Is.False);
            Assert.That(profile.MemberwiseEquals(changedJob), Is.False);
            Assert.That(profile.MemberwiseEquals(changedScenario), Is.False);
            Assert.That(profile.MemberwiseEquals(blank), Is.False);
        }
    }

    [Test]
    [RunOnSide(Side.Server)]
    public void CloneDoesNotSharePriorities()
    {
        var profile = new HumanoidCharacterProfile()
            .WithScenarioJobPriorities(Scenario, new() { [Engineer] = JobPriority.High });
        var clone = profile.Clone();

        clone.SunriseProfile.ScenarioJobPriorities[Scenario][Engineer] = JobPriority.Low;

        Assert.That(profile.GetScenarioJobPriorities(Scenario)[Engineer], Is.EqualTo(JobPriority.High));
    }

    [Test]
    [RunOnSide(Side.Server)]
    public void ScenarioInheritsOrdinaryPrioritiesUntilEdited()
    {
        var priorities = new Dictionary<ProtoId<JobPrototype>, JobPriority>
        {
            [Captain] = JobPriority.High,
            [Engineer] = JobPriority.Medium,
        };
        var ordinary = new HumanoidCharacterProfile().WithJobPriorities(priorities);

        Assert.That(ordinary.ForScenario(Scenario), Is.SameAs(ordinary));

        var edited = ordinary.WithScenarioJobPriority(
            SProtoMan.Index<ScenarioPrototype>(Scenario),
            Janitor,
            JobPriority.High,
            SProtoMan);

        using (Assert.EnterMultipleScope())
        {
            // Капитана в сценарии нет, поэтому в набор он не попадает.
            Assert.That(
                edited.ForScenario(Scenario).JobPriorities,
                Is.EqualTo(new Dictionary<ProtoId<JobPrototype>, JobPriority>
                {
                    [Engineer] = JobPriority.Medium,
                    [Janitor] = JobPriority.High,
                }));
            Assert.That(edited.ForScenario(OtherScenario), Is.SameAs(edited));
            Assert.That(edited.JobPriorities, Is.EqualTo(ordinary.JobPriorities));
            Assert.That(edited.WithoutScenarioJobPriorities(Scenario).MemberwiseEquals(ordinary), Is.True);
        }
    }

    [Test]
    [RunOnSide(Side.Server)]
    public void NewHighPriorityLowersPreviousOne()
    {
        var scenario = SProtoMan.Index<ScenarioPrototype>(Scenario);

        // У нового профиля высокий приоритет стоит на пассажире.
        var profile = new HumanoidCharacterProfile()
            .WithScenarioJobPriority(scenario, Engineer, JobPriority.High, SProtoMan)
            .WithScenarioJobPriority(scenario, Cargo, JobPriority.High, SProtoMan);

        Assert.That(
            profile.GetScenarioJobPriorities(Scenario),
            Is.EqualTo(new Dictionary<ProtoId<JobPrototype>, JobPriority>
            {
                [Passenger] = JobPriority.Medium,
                [Engineer] = JobPriority.Medium,
                [Cargo] = JobPriority.High,
            }));
    }

    [Test]
    [RunOnSide(Side.Server)]
    public void ClearedScenarioReturnsToInheritanceOnlyAfterSaving()
    {
        var profile = new HumanoidCharacterProfile()
            .WithScenarioJobPriority(
                SProtoMan.Index<ScenarioPrototype>(Scenario),
                Passenger,
                JobPriority.Never,
                SProtoMan);

        // Иначе в редакторе снятая роль сразу вернулась бы к приоритету обычной станции.
        Assert.That(profile.GetScenarioJobPriorities(Scenario), Is.Empty);

        Validate(profile);

        Assert.That(profile.HasScenarioJobPriorities(Scenario), Is.False);
    }

    [Test]
    [RunOnSide(Side.Server)]
    public void RandomCharacterKeepsJobSettings()
    {
        var profile = new HumanoidCharacterProfile()
            .WithScenarioJobPriorities(Scenario, new() { [Engineer] = JobPriority.High })
            .WithJobAlternativeTitle(Engineer, "job-alt-title-technician");

        var random = HumanoidCharacterProfile.Random(HumanoidCharacterProfile.RandomizeConfigAll, profile);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(
                random.SunriseProfile.ScenarioJobPriorities,
                Is.EqualTo(profile.SunriseProfile.ScenarioJobPriorities));
            Assert.That(
                random.SunriseProfile.JobAlternativeTitles,
                Is.EqualTo(profile.SunriseProfile.JobAlternativeTitles));
        }
    }

    private void Validate(HumanoidCharacterProfile profile)
    {
        profile.EnsureValid(ServerSession!, Server.InstanceDependencyCollection, []);
    }
}
