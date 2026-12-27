using Content.Server._Sunrise.StationMetrics;
using Content.Server._Sunrise.Storyteller.Systems;
using NUnit.Framework;

namespace Content.Tests.Server._Sunrise.StationMetrics;

[TestFixture]
[TestOf(typeof(StationMetricsFormulas))]
public sealed class StationMetricsFormulasTest
{
    private const float Tolerance = 0.001f;

    [Test]
    public void NoiseFactorsAffectOnlyLegacyStress()
    {
        var metrics = new StationMetricsSnapshot
        {
            TotalPlayers = 50,
            AntagonistStressScore = 20f,
            AnomaliesCount = 5,
            GhostCount = 5,
            StressAlertLevel = 10f,
            ActiveErtCount = 5,
            TrashCount = 5000,
        };

        StationMetricsFormulas.ApplyCrewStress(ref metrics);

        Assert.That(metrics.CrewStress, Is.Zero);
        Assert.That(metrics.LegacyCrewStress, Is.GreaterThan(50f));
    }

    [Test]
    public void RealCrisisReachesMaximumStress()
    {
        var metrics = new StationMetricsSnapshot
        {
            TotalPlayers = 10,
            AtmosphereUnsafeRatio = 0.4f,
            PowerGridDeficitRatio = 0.5f,
            TeslaActive = true,
            LoudAntagonistStressScore = 20f,
            Decision = new StationDecisionInputs
            {
                RosterCommandCount = 2,
                DeadCommandCount = 1,
                RosterCrewCount = 8,
                DeadCrewCount = 4,
                AverageCrewDamage = 100f,
            },
        };

        StationMetricsFormulas.ApplyCrewStress(ref metrics);

        Assert.Multiple(() =>
        {
            Assert.That(metrics.StressDead, Is.EqualTo(45f).Within(Tolerance));
            Assert.That(metrics.StressAtmosphere, Is.EqualTo(25f).Within(Tolerance));
            Assert.That(metrics.StressPower, Is.EqualTo(10f).Within(Tolerance));
            Assert.That(metrics.StressContainment, Is.EqualTo(40f).Within(Tolerance));
            Assert.That(metrics.StressDamage, Is.EqualTo(10f).Within(Tolerance));
            Assert.That(metrics.StressLoudAntagonist, Is.EqualTo(15f).Within(Tolerance));
            Assert.That(metrics.CrewStress, Is.EqualTo(100f));
        });
    }

    [Test]
    public void OnlyLoudAntagonistsContributeToCrewStress()
    {
        var silentOnly = new StationMetricsSnapshot
        {
            TotalPlayers = 20,
            AntagonistStressScore = 20f,
            SilentAntagonistStressScore = 20f,
        };
        StationMetricsFormulas.ApplyCrewStress(ref silentOnly);

        var loud = new StationMetricsSnapshot
        {
            TotalPlayers = 20,
            AntagonistStressScore = 20f,
            LoudAntagonistStressScore = 10f,
            SilentAntagonistStressScore = 10f,
        };
        StationMetricsFormulas.ApplyCrewStress(ref loud);

        Assert.Multiple(() =>
        {
            Assert.That(silentOnly.StressLoudAntagonist, Is.Zero);
            Assert.That(silentOnly.CrewStress, Is.Zero);
            Assert.That(loud.StressLoudAntagonist, Is.EqualTo(10f).Within(Tolerance));
            Assert.That(loud.CrewStress, Is.EqualTo(10f).Within(Tolerance));
        });
    }

    [TestCase(1, 1, 4, 0, 18f)]
    [TestCase(1, 0, 4, 1, 13.5f)]
    [TestCase(1, 0, 4, 2, 27f)]
    [TestCase(0, 0, 4, 2, 45f)]
    [TestCase(2, 1, 0, 0, 45f)]
    [TestCase(0, 0, 0, 0, 0f)]
    public void DeadStressUsesRosterShares(int command, int deadCommand, int crew, int deadCrew, float expected)
    {
        var metrics = new StationMetricsSnapshot
        {
            TotalPlayers = 1,
            Decision = new StationDecisionInputs
            {
                RosterCommandCount = command,
                DeadCommandCount = deadCommand,
                RosterCrewCount = crew,
                DeadCrewCount = deadCrew,
            },
        };

        StationMetricsFormulas.ApplyCrewStress(ref metrics);
        Assert.That(metrics.StressDead, Is.EqualTo(expected).Within(Tolerance));
    }

    [Test]
    public void CargoAndMaterialsAffectOnlyLegacyStrength()
    {
        var metrics = new StationMetricsSnapshot
        {
            CargoBalance = 1_000_000,
            MaterialStrengthScore = 50_000f,
            MaxResearchStorytellerScore = 100f,
            Decision = new StationDecisionInputs { MaterialScore = 50_000f },
        };
        StationMetricsFormulas.ApplyStationStrength(ref metrics, StationStrengthScales.Default);

        Assert.That(metrics.StationStrength, Is.Zero);
        Assert.That(metrics.StrengthMaterials, Is.EqualTo(15f).Within(Tolerance));
        Assert.That(metrics.LegacyStationStrength, Is.EqualTo(30f).Within(Tolerance));
    }

    [Test]
    public void FullStrengthIsHundred()
    {
        var metrics = new StationMetricsSnapshot
        {
            SecurityCount = 15,
            MaxResearchStorytellerScore = 100f,
            Decision = new StationDecisionInputs
            {
                ArmedCrewScore = 10f,
                MechScore = 50f,
                SiliconScore = 20f,
                TechnologyScore = 100f,
            },
        };

        StationMetricsFormulas.ApplyStationStrength(ref metrics, StationStrengthScales.Default);

        Assert.That(metrics.StrengthMechs, Is.EqualTo(15f));
        Assert.That(metrics.StrengthSilicons, Is.EqualTo(15f));
        Assert.That(metrics.StrengthTechnology, Is.EqualTo(10f).Within(Tolerance));
        Assert.That(metrics.StationStrength, Is.EqualTo(100f).Within(Tolerance));
    }

    [Test]
    public void SmoothingLimitsSuddenDrops()
    {
        Assert.Multiple(() =>
        {
            Assert.That(StationMetricsFormulas.Ema(null, 8f, 0.25f), Is.EqualTo(8f));
            Assert.That(StationMetricsFormulas.Ema(8f, 0f, 0.25f), Is.EqualTo(6f).Within(Tolerance));
            Assert.That(StationMetricsFormulas.DecayingMax(100f, 0f, 0.05f), Is.EqualTo(95f).Within(Tolerance));
            Assert.That(StationMetricsFormulas.DecayingMax(100f, 120f, 0.05f), Is.EqualTo(120f));
        });
    }

    [Test]
    public void MechScoreStaysInDesignRange()
    {
        Assert.Multiple(() =>
        {
            Assert.That(StationMetricsFormulas.MechScore(100f, 0), Is.EqualTo(0.5f).Within(Tolerance));
            Assert.That(StationMetricsFormulas.MechScore(1000f, 0), Is.EqualTo(1f).Within(Tolerance));
            Assert.That(StationMetricsFormulas.MechScore(100f, 1), Is.EqualTo(4f).Within(Tolerance));
            Assert.That(StationMetricsFormulas.MechScore(1000f, 10), Is.EqualTo(6f).Within(Tolerance));
        });
    }

    [Test]
    public void RepeatedEventWeightRecovers()
    {
        Assert.Multiple(() =>
        {
            Assert.That(StorytellerSystem.CalculateRepeatModifier(0f, 60f, 0.1f), Is.EqualTo(0.1f).Within(Tolerance));
            Assert.That(StorytellerSystem.CalculateRepeatModifier(30f, 60f, 0.1f), Is.EqualTo(0.55f).Within(Tolerance));
            Assert.That(StorytellerSystem.CalculateRepeatModifier(90f, 60f, 0.1f), Is.EqualTo(1f).Within(Tolerance));
        });
    }
}
