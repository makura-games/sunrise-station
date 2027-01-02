using System.Globalization;
using System.Linq;
using Content.Shared._Sunrise.SunriseCCVars;
using Prometheus;

namespace Content.Server._Sunrise.StationMetrics;

public sealed partial class StationMetricsSystem
{
    /*
     * Экспорт снимка в Prometheus (ss14_station_*) и структурированный лог для Loki.
     */

    private static readonly StationGauge[] Gauges =
    [
        new("total_players", "Players currently in-game.", static m => m.TotalPlayers),
        new("alive_players", "Living players on the main station.", static m => m.AliveCount),
        new("alive_crew", "Living non-security, non-antagonist crew.", static m => m.AliveCrewCount),
        new("dead_players", "Dead players.", static m => m.DeadCount),
        new("ghost_players", "Ghosts of still living bodies.", static m => m.GhostCount),
        new("security_count", "Living security personnel.", static m => m.SecurityCount),
        new("crew_roster_count", "Crew minds assigned to station jobs.", static m => m.CrewRosterCount),
        new("roster_command_count", "Roster minds with command jobs.", static m => m.RosterCommandCount),
        new("roster_crew_count", "Roster minds without command jobs.", static m => m.RosterCrewCount),
        new("dead_command_count", "Dead command staff on the roster.", static m => m.DeadCommandCount),
        new("dead_crew_count", "Dead non-command crew on the roster.", static m => m.DeadCrewCount),
        new("player_join_rate", "Lobby joins in the last 10 minutes.", static m => m.PlayerJoinRate),
        new("player_leave_rate", "Disconnects in the last 10 minutes.", static m => m.PlayerLeaveRate),
        new("available_ghost_roles", "Available ghost roles.", static m => m.AvailableGhostRoles),
        new("atmos_unsafe_ratio", "Ratio of atmos monitors in an unsafe state.", static m => m.AtmosphereUnsafeRatio),
        new("power_deficit_ratio", "Ratio of drained APCs.", static m => m.PowerGridDeficitRatio),
        new("total_tiles", "Atmos monitor count used as a station size proxy.", static m => m.TotalStationTiles),
        new("average_crew_damage", "Average damage across living players.", static m => m.AverageCrewDamage),
        new("singularity_active", "Singularity is active (0 or 1).", static m => m.SingularityActive ? 1 : 0),
        new("singularity_contained", "Singularity is contained (0 or 1).", static m => m.SingularityContained ? 1 : 0),
        new("tesla_active", "Tesla is active (0 or 1).", static m => m.TeslaActive ? 1 : 0),
        new("tesla_contained", "Tesla is contained (0 or 1).", static m => m.TeslaContained ? 1 : 0),
        new("containment_breach", "Singularity or tesla is loose (0 or 1).", static m => m.ActiveContainmentBreach ? 1 : 0),
        new("active_antagonist_count", "Living antagonists.", static m => m.ActiveAntagonistCount),
        new("loud_antagonist_count", "Living loud or revealed antagonists.", static m => m.LoudAntagonistCount),
        new("silent_antagonist_count", "Living silent antagonists.", static m => m.SilentAntagonistCount),
        new("antagonist_stress_score", "Raw antagonist stress score.", static m => m.AntagonistStressScore),
        new("loud_antagonist_stress_score", "Raw loud antagonist stress score.", static m => m.LoudAntagonistStressScore),
        new("silent_antagonist_stress_score", "Raw silent antagonist stress score.", static m => m.SilentAntagonistStressScore),
        new("anomalies_count", "Active anomalies.", static m => m.AnomaliesCount),
        new("active_artifacts_count", "Active uncontained artifact nodes.", static m => m.ActiveArtifactsCount),
        new("puddles_count", "Puddles excluding footprints.", static m => m.PuddlesCount),
        new("footprints_count", "Footprints.", static m => m.FootprintsCount),
        new("trash_count", "Trash items on the station floor.", static m => m.TrashCount),
        new("cargo_balance", "Primary cargo balance.", static m => m.CargoBalance),
        new("cargo_spent", "Funds spent on cargo orders this round.", static m => m.CargoSpentTotal),
        new("science_points", "Available research points.", static m => m.SciencePoints),
        new("research_score", "Weighted score of unlocked technologies.", static m => m.ResearchStorytellerScore),
        new("max_research_score", "Weighted score of the full technology catalog.", static m => m.MaxResearchStorytellerScore),
        new("unlocked_technology_count", "Unlocked technologies.", static m => m.UnlockedTechnologyCount),
        new("total_technology_count", "Technologies in the catalog.", static m => m.TotalTechnologyCount),
        new("material_strength_score", "Raw weighted material score.", static m => m.MaterialStrengthScore),
        new("crew_weapon_count", "Living crew members carrying a weapon.", static m => m.CrewWeaponCount),
        new("armed_crew_score", "Raw armed crew score.", static m => m.ArmedCrewScore),
        new("active_ert_count", "Living special operations members, including CBURN and death squad.", static m => m.ActiveErtCount),
        new("active_ert_helpful_count", "Living ERT members.", static m => m.ActiveErtHelpfulCount),
        new("active_death_squad_count", "Living death squad members.", static m => m.ActiveDeathSquadCount),
        new("active_cburn_count", "Living CBURN members.", static m => m.ActiveCburnCount),
        new("combat_mech_count", "Working station mechs with combat equipment.", static m => m.StationCombatMechCount),
        new("utility_mech_count", "Working station mechs without combat equipment.", static m => m.StationUtilityMechCount),
        new("hostile_mech_count", "Working mechs piloted by antagonists.", static m => m.HostileMechCount),
        new("mech_combat_score", "Raw station mech score.", static m => m.MechCombatScore),
        new("loyal_borg_count", "Living loyal station cyborgs.", static m => m.LoyalBorgCount),
        new("loyal_ai_count", "Living loyal station AIs.", static m => m.LoyalAiCount),
        new("hostile_silicon_count", "Living hostile, emagged, or antagonist silicons.", static m => m.HostileSiliconCount),
        new("silicon_combat_score", "Raw loyal station silicon score.", static m => m.SiliconCombatScore),
        new("crew_stress", "Crew stress used for decisions (0 to 100).", static m => m.CrewStress),
        new("legacy_crew_stress", "Crew stress by the old formula, for comparison.", static m => m.LegacyCrewStress),
        new("stress_dead", "Stress from dead crew.", static m => m.StressDead),
        new("stress_atmosphere", "Stress from unsafe atmosphere.", static m => m.StressAtmosphere),
        new("stress_power", "Stress from power deficit.", static m => m.StressPower),
        new("stress_containment", "Stress from containment breach.", static m => m.StressContainment),
        new("stress_damage", "Stress from crew damage.", static m => m.StressDamage),
        new("stress_loud_antagonist", "Stress from loud and revealed antagonists.", static m => m.StressLoudAntagonist),
        new("stress_antagonist", "Diagnostic stress from all antagonists, not part of crew_stress.", static m => m.StressAntagonist),
        new("stress_alert_level", "Diagnostic stress from alert levels, not part of crew_stress.", static m => m.StressAlertLevel),
        new("stress_anomaly", "Diagnostic stress from anomalies and artifacts, not part of crew_stress.", static m => m.StressAnomaly),
        new("stress_mess", "Diagnostic stress from mess, not part of crew_stress.", static m => m.StressMess),
        new("stress_ghost", "Diagnostic stress from ghosts of living crew, not part of crew_stress.", static m => m.StressGhost),
        new("stress_economy", "Diagnostic stress from economy, not part of crew_stress.", static m => m.StressEconomy),
        new("stress_ert", "Diagnostic stress from special operations presence, not part of crew_stress.", static m => m.StressErt),
        new("strength", "Station strength used for decisions (0 to 100), storyteller-independent scales.", static m => m.StationStrength),
        new("legacy_strength", "Station strength by the old formula, for comparison.", static m => m.LegacyStationStrength),
        new("strength_security", "Strength from security.", static m => m.StrengthSecurity),
        new("strength_armed_crew", "Strength from armed crew, smoothed.", static m => m.StrengthArmedCrew),
        new("strength_mechs", "Strength from mechs, smoothed.", static m => m.StrengthMechs),
        new("strength_silicons", "Strength from loyal station silicons, smoothed.", static m => m.StrengthSilicons),
        new("strength_technology", "Strength from technologies, round maximum.", static m => m.StrengthTechnology),
        new("strength_materials", "Strength from materials, decaying maximum.", static m => m.StrengthMaterials),
        new("strength_cargo", "Diagnostic strength from cargo balance, not part of station_strength.", static m => m.StrengthCargo),
    ];

    private static readonly Gauge AlertLevelGauge = Metrics.CreateGauge(
        "ss14_station_alert_level",
        "Main station alert level (0 = Green, 1 = Blue, 2 = Violet, 3 = Yellow, 4 = Red, 5 = Gamma, 6 = Delta, 7 = Epsilon, -1 = unknown).");

    private static readonly Gauge CrewDistributionGauge = Metrics.CreateGauge(
        "ss14_station_crew_distribution",
        "Living crew per department.",
        new GaugeConfiguration { LabelNames = ["department"] });

    private ISawmill _telemetry = default!;

    private void InitializeTelemetry()
    {
        _telemetry = Logger.GetSawmill("station_metrics");
        _telemetry.Level = LogLevel.Info;
    }

    private void UpdatePrometheusGauges(in StationMetricsSnapshot metrics)
    {
        foreach (var gauge in Gauges)
        {
            gauge.Set(metrics);
        }

        AlertLevelGauge.Set(GetMainAlertLevelNumeric());

        foreach (var (department, count) in metrics.CrewDistribution)
        {
            CrewDistributionGauge.WithLabels(department).Set(count);
        }
    }

    private void LogTelemetry(in StationMetricsSnapshot metrics)
    {
        if (!_cfg.GetCVar(SunriseCCVars.StationMetricsTelemetryEnabled))
            return;

        TryGetMainAlertLevel(out var alertLevel);

        var parts = new List<string>(Gauges.Length + 2) { $"alert={alertLevel}" };
        foreach (var gauge in Gauges)
        {
            parts.Add($"{gauge.Name}={gauge.Read(metrics).ToString("0.####", CultureInfo.InvariantCulture)}");
        }

        var distribution = metrics.CrewDistribution
            .Where(pair => pair.Value > 0)
            .OrderByDescending(pair => pair.Value)
            .Select(pair => $"{pair.Key}:{pair.Value}");
        parts.Add($"crew_distribution={string.Join(",", distribution)}");

        _telemetry.Info(string.Join(" ", parts));
    }

    /// <summary>
    /// Связывает поле снимка с метрикой, чтобы Prometheus и Loki всегда получали одинаковый набор.
    /// </summary>
    private sealed class StationGauge(string name, string help, Func<StationMetricsSnapshot, double> read)
    {
        private readonly Gauge _gauge = Metrics.CreateGauge($"ss14_station_{name}", help);

        public string Name => name;

        public double Read(in StationMetricsSnapshot metrics) => read(metrics);

        public void Set(in StationMetricsSnapshot metrics) => _gauge.Set(read(metrics));
    }
}
