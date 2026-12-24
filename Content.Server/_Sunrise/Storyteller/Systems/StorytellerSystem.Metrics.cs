using System.Globalization;
using System.Linq;
using Prometheus;
using Content.Server._Sunrise.StationMetrics;
using Content.Server._Sunrise.Storyteller.Components;
using Content.Shared._Sunrise.Storyteller.Prototypes;
using Content.Shared._Sunrise.SunriseCCVars;

namespace Content.Server._Sunrise.Storyteller.Systems;

public sealed partial class StorytellerSystem
{
    private ISawmill _sawmill = default!;

    // Prometheus Metrics
    private static readonly Gauge CrewStressGauge = Metrics.CreateGauge(
        "ss14_storyteller_crew_stress",
        "Current stress rating of the crew (0 to 100).");

    private static readonly Gauge ThreatBudgetGauge = Metrics.CreateGauge(
        "ss14_storyteller_threat_budget",
        "Current threat budget available to spend on challenging events.");
    private static readonly Gauge MajorThreatBudgetGauge = Metrics.CreateGauge(
        "ss14_storyteller_major_threat_budget",
        "Current major threat budget available to spend on major antag/calm events.");
    private static readonly Gauge PacingStateGauge = Metrics.CreateGauge(
        "ss14_storyteller_pacing_state",
        "Current storyteller pacing state (0 = Relaxation, 1 = BuildUp, 2 = Peak, 3 = Recovery).");

    private static readonly Gauge StorytellerTypeGauge = Metrics.CreateGauge(
        "ss14_storyteller_type",
        "Current storyteller type (0 = Calm, 1 = Classic, 2 = Insane).");

    private static readonly Gauge StationStrengthGauge = Metrics.CreateGauge(
        "ss14_storyteller_station_strength",
        "Normalized defensive and technological strength score of the station (0 to 100).");

    private static readonly Gauge MaxThreatBudgetGauge = Metrics.CreateGauge(
        "ss14_storyteller_max_threat_budget",
        "Maximum threat budget cap for this storyteller rule.");

    private static readonly Counter EventsTriggeredCounter = Metrics.CreateCounter(
        "ss14_storyteller_events_triggered_total",
        "Total number of events triggered by the storyteller.",
        new CounterConfiguration
        {
            LabelNames = new[] { "event_id", "threat_type" }
        });

    private void InitializeMetrics()
    {
        _sawmill = Logger.GetSawmill("storyteller");
        _sawmill.Level = LogLevel.Info;
    }

    private void UpdatePrometheusGauges(StorytellerRuleComponent comp, in StationMetricsSnapshot metrics)
    {
        // Остальные показатели станции экспортирует StationMetricsSystem под префиксом ss14_station_*.
        CrewStressGauge.Set(comp.CrewStress);
        StationStrengthGauge.Set(metrics.StationStrength);
        ThreatBudgetGauge.Set(comp.ThreatBudget);
        MajorThreatBudgetGauge.Set(comp.MajorThreatBudget);
        MaxThreatBudgetGauge.Set(comp.MaxThreatBudget);
        PacingStateGauge.Set((double) comp.PacingState);
        StorytellerTypeGauge.Set((double) comp.StorytellerType);
    }

    private void LogStorytellerState(StorytellerRuleComponent comp, StorytellerPacingState? oldState)
    {
        if (!_cfg.GetCVar(SunriseCCVars.StorytellerTelemetryEnabled))
            return;

        var message = $"State changed: {oldState} -> {comp.PacingState}. Crew stress: {comp.CrewStress.ToString("F1", CultureInfo.InvariantCulture)}, Threat budget: {comp.ThreatBudget.ToString("F1", CultureInfo.InvariantCulture)}, Major budget: {comp.MajorThreatBudget.ToString("F1", CultureInfo.InvariantCulture)}";
        _sawmill.Debug(message);
    }

    private void LogTelemetryTick(StorytellerRuleComponent comp, in StationMetricsSnapshot metrics, bool debug = true)
    {
        if (!_cfg.GetCVar(SunriseCCVars.StorytellerTelemetryEnabled))
            return;

        var inv = CultureInfo.InvariantCulture;
        static string F1(float v, IFormatProvider p) => v.ToString("F1", p);
        static string F2(float v, IFormatProvider p) => v.ToString("F2", p);
        static string F4(float v, IFormatProvider p) => v.ToString("F4", p);

        var maxBudgetModifier = 1f;
        if (ProtoMan.TryIndex<StorytellerTypePrototype>(comp.StorytellerType.ToString(), out var typeProto))
        {
            maxBudgetModifier = typeProto.MaxBudgetModifier;
        }
        var maxBudget = comp.MaxThreatBudget * maxBudgetModifier;

        _stationMetrics.TryGetMainAlertLevel(out var alertLevel);

        var message =
            $"Tick - State: {comp.PacingState}, Type: {comp.StorytellerType}, Alert: {alertLevel}, " +
            $"Crew Stress: {F2(comp.CrewStress, inv)}, Threat Budget: {F2(comp.ThreatBudget, inv)}/{F1(maxBudget, inv)}, " +
            $"Major Budget: {F2(comp.MajorThreatBudget, inv)}/{F1(maxBudget, inv)}, " +
            $"Players: {metrics.AliveCount}/{metrics.TotalPlayers} (Dead: {metrics.DeadCount}, Ghosts: {metrics.GhostCount}, Sec: {metrics.SecurityCount}), " +
            $"Roster: {metrics.CrewRosterCount} (Command/Crew: {metrics.RosterCommandCount}/{metrics.RosterCrewCount}, Dead Cmd/Crew: {metrics.DeadCommandCount}/{metrics.DeadCrewCount}), " +
            $"Join/Leave Rate: {F1(metrics.PlayerJoinRate, inv)}/{F1(metrics.PlayerLeaveRate, inv)}, " +
            $"Economy: Cargo {metrics.CargoBalance}, Science {metrics.SciencePoints}, " +
            $"Station Strength: {F1(metrics.StationStrength, inv)} " +
            $"(Armed {F1(metrics.StrengthArmedCrew, inv)}, Sec {F1(metrics.StrengthSecurity, inv)}, Cargo {F1(metrics.StrengthCargo, inv)}, Tech {F1(metrics.StrengthTechnology, inv)}, Mats {F1(metrics.StrengthMaterials, inv)}, Mechs {F1(metrics.StrengthMechs, inv)}), " +
            $"Material Score: {F1(metrics.MaterialStrengthScore, inv)}, " +
            $"Stress: Dead {F2(metrics.StressDead, inv)}, Ghost {F2(metrics.StressGhost, inv)}, Antag {F2(metrics.StressAntagonist, inv)}, Contain {F2(metrics.StressContainment, inv)}, Econ {F2(metrics.StressEconomy, inv)}, " +
            $"Dmg {F2(metrics.StressDamage, inv)}, Anomaly {F2(metrics.StressAnomaly, inv)}, Mess {F2(metrics.StressMess, inv)}, Power {F2(metrics.StressPower, inv)}, Atmos {F2(metrics.StressAtmosphere, inv)}, " +
            $"StressAlertLevel: {F2(metrics.StressAlertLevel, inv)}, " +
            $"Atmos Unsafe: {F4(metrics.AtmosphereUnsafeRatio, inv)}, Power Deficit: {F4(metrics.PowerGridDeficitRatio, inv)}, Tiles: {metrics.TotalStationTiles}, " +
            $"Weapons: {metrics.CrewWeaponCount}, Antags: {metrics.ActiveAntagonistCount}, ERT: {metrics.ActiveErtCount}, " +
            $"Singularity: {metrics.SingularityActive}/{metrics.SingularityContained}, Tesla: {metrics.TeslaActive}/{metrics.TeslaContained}, " +
            $"Research: {metrics.UnlockedTechnologyCount}/{metrics.TotalTechnologyCount} techs " +
            $"(score {F1(metrics.ResearchStorytellerScore, inv)}/{F1(metrics.MaxResearchStorytellerScore, inv)}), Ghost Roles: {metrics.AvailableGhostRoles}, " +
            $"Anomalies: {metrics.AnomaliesCount}, Artifacts: {metrics.ActiveArtifactsCount}, " +
            $"Mess: Puddles {metrics.PuddlesCount}, Footprints {metrics.FootprintsCount}, Trash {metrics.TrashCount}, Avg Damage {F2(metrics.AverageCrewDamage, inv)}, " +
            $"Legacy: Stress {F2(metrics.LegacyCrewStress, inv)}, Strength {F1(metrics.LegacyStationStrength, inv)}";

        var crewDist = metrics.CrewDistribution
            .Where(kv => kv.Value > 0)
            .OrderByDescending(kv => kv.Value)
            .Select(kv => $"{kv.Key}={kv.Value}");
        var distText = string.Join(", ", crewDist);
        if (!string.IsNullOrEmpty(distText))
            message += $", CrewDist: {distText}";

        if (debug)
            _sawmill.Debug(message);
        else
            _sawmill.Info(message);
    }

    private void RecordEventTriggered(string eventId, StorytellerMetadataPrototype metadata)
    {
        EventsTriggeredCounter.WithLabels(eventId, metadata.ThreatType.ToString()).Inc();

        if (!_cfg.GetCVar(SunriseCCVars.StorytellerTelemetryEnabled))
            return;

        _sawmill.Info($"Triggered event: {eventId} (Threat Type: {metadata.ThreatType}, Cost: {metadata.ThreatCost.ToString("F1", CultureInfo.InvariantCulture)})");
    }
}
