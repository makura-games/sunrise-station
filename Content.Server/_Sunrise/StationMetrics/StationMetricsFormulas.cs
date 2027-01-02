namespace Content.Server._Sunrise.StationMetrics;

/// <summary>
/// Чистые формулы стресса, силы и сглаживания без обращения к состоянию мира.
/// </summary>
public static class StationMetricsFormulas
{
    /// <summary>
    /// Экспоненциальное сглаживание. Первый замер принимается без изменений.
    /// </summary>
    public static float Ema(float? previous, float current, float alpha)
    {
        return previous is { } prev ? prev + (current - prev) * Math.Clamp(alpha, 0f, 1f) : current;
    }

    /// <summary>
    /// Максимум, который опускается к текущему значению не быстрее заданной доли за замер.
    /// </summary>
    public static float DecayingMax(float previous, float current, float decay)
    {
        return MathF.Max(current, previous * (1f - Math.Clamp(decay, 0f, 1f)));
    }

    /// <summary>
    /// Вклад одного исправного меха в силу станции.
    /// </summary>
    public static float MechScore(float maxIntegrity, int combatModules)
    {
        const float range = StationMetricsConfig.MechIntegrityHigh - StationMetricsConfig.MechIntegrityLow;
        var durability = Math.Clamp((maxIntegrity - StationMetricsConfig.MechIntegrityLow) / range, 0f, 1f);

        if (combatModules <= 0)
        {
            return MathHelper.Lerp(
                StationMetricsConfig.MechUtilityMinScore,
                StationMetricsConfig.MechUtilityMaxScore,
                durability);
        }

        var extraModules = Math.Min(combatModules - 1, StationMetricsConfig.MechCombatMaxExtraModules);
        return StationMetricsConfig.MechCombatMinScore
               + durability * StationMetricsConfig.MechCombatIntegrityBonus
               + extraModules * StationMetricsConfig.MechCombatExtraModuleBonus;
    }

    /// <summary>
    /// Заполняет новые и старые показатели стресса экипажа.
    /// </summary>
    public static void ApplyCrewStress(ref StationMetricsSnapshot metrics)
    {
        ref var input = ref metrics.Decision;

        metrics.StressDead = CalculateDeadStress(input);
        metrics.StressAtmosphere = Ratio(metrics.AtmosphereUnsafeRatio, StationMetricsConfig.StressAtmosphereFullRatio) *
                                   StationMetricsConfig.StressAtmosphereMax;
        metrics.StressPower = Ratio(
            metrics.PowerGridDeficitRatio - StationMetricsConfig.StressPowerDeadZone,
            StationMetricsConfig.StressPowerFullRatio - StationMetricsConfig.StressPowerDeadZone) * StationMetricsConfig.StressPowerMax;
        metrics.StressContainment = metrics.ActiveContainmentBreach ? StationMetricsConfig.StressContainmentMax : 0f;
        metrics.StressDamage = Math.Clamp(
            input.AverageCrewDamage * StationMetricsConfig.StressDamageCoefficient,
            0f,
            StationMetricsConfig.StressDamageMax);
        metrics.StressLoudAntagonist = Math.Clamp(metrics.LoudAntagonistStressScore, 0f, StationMetricsConfig.StressLoudAntagonistMax);

        ApplyDiagnosticStress(ref metrics);

        if (metrics.TotalPlayers == 0 && metrics.CrewRosterCount == 0)
        {
            metrics.CrewStress = 0f;
            metrics.LegacyCrewStress = 0f;
            return;
        }

        metrics.CrewStress = Math.Clamp(
            metrics.StressDead + metrics.StressAtmosphere + metrics.StressPower + metrics.StressContainment +
            metrics.StressDamage + metrics.StressLoudAntagonist,
            0f,
            StationMetricsConfig.StressMax);
        metrics.LegacyCrewStress = CalculateLegacyCrewStress(metrics);
    }

    /// <summary>
    /// Заполняет новые и старые показатели силы станции с заданными масштабами.
    /// </summary>
    public static void ApplyStationStrength(ref StationMetricsSnapshot metrics, StationStrengthScales scales)
    {
        ref var input = ref metrics.Decision;
        var technologyScale = scales.Technology > 0f ? scales.Technology : metrics.MaxResearchStorytellerScore;

        var security = Ratio(metrics.SecurityCount,
            MathF.Max(scales.Security, input.AliveCount * StationMetricsConfig.SecurityAliveShare));
        var armed = Ratio(input.ArmedCrewScore, MathF.Max(scales.ArmedCrew, input.AliveCrewCount));

        metrics.StrengthSecurity = security * StationMetricsConfig.StrengthSecurityMax;
        metrics.StrengthArmedCrew = armed * StationMetricsConfig.StrengthArmedCrewMax;
        metrics.StrengthMechs = Math.Clamp(input.MechScore, 0f, StationMetricsConfig.StrengthMechsMax);
        metrics.StrengthSilicons = Math.Clamp(input.SiliconScore, 0f, StationMetricsConfig.StrengthSiliconsMax);
        metrics.StrengthTechnology = Ratio(input.TechnologyScore, technologyScale) * StationMetricsConfig.StrengthTechnologyMax;
        metrics.StrengthMaterials = Ratio(input.MaterialScore, scales.Materials) * StationMetricsConfig.LegacyStrengthMaterialsMax;
        metrics.StationStrength = Math.Clamp(
            metrics.StrengthSecurity + metrics.StrengthArmedCrew + metrics.StrengthMechs +
            metrics.StrengthSilicons + metrics.StrengthTechnology,
            0f,
            StationMetricsConfig.StrengthMax);

        metrics.StrengthCargo = Ratio(metrics.CargoBalance, scales.Cargo) * StationMetricsConfig.LegacyStrengthCargoMax;

        var legacySecurity = Ratio(metrics.SecurityCount,
            MathF.Max(scales.Security, metrics.AliveCount * StationMetricsConfig.SecurityAliveShare));
        var legacyArmed = Ratio(metrics.ArmedCrewScore, MathF.Max(scales.ArmedCrew, metrics.AliveCrewCount));
        metrics.LegacyStationStrength = Math.Clamp(
            legacyArmed * StationMetricsConfig.LegacyStrengthArmedCrewMax
            + legacySecurity * StationMetricsConfig.LegacyStrengthSecurityMax
            + metrics.StrengthCargo
            + Ratio(metrics.ResearchStorytellerScore, technologyScale) * StationMetricsConfig.LegacyStrengthTechnologyMax
            + Ratio(metrics.MaterialStrengthScore, scales.Materials) * StationMetricsConfig.LegacyStrengthMaterialsMax,
            0f,
            StationMetricsConfig.StrengthMax);
    }

    private static float CalculateDeadStress(in StationDecisionInputs input)
    {
        var commandShare = StationMetricsConfig.StressDeadCommandShare;

        // Пустая часть ростера отдаёт свой вес другой, иначе гибель всего экипажа не даст максимума.
        if (input.RosterCommandCount == 0)
            commandShare = 0f;
        else if (input.RosterCrewCount == 0)
            commandShare = 1f;

        var command = Ratio(input.DeadCommandCount, input.RosterCommandCount * StationMetricsConfig.StressDeadFullShare);
        var crew = Ratio(input.DeadCrewCount, input.RosterCrewCount * StationMetricsConfig.StressDeadFullShare);
        return (command * commandShare + crew * (1f - commandShare)) * StationMetricsConfig.StressDeadMax;
    }

    private static void ApplyDiagnosticStress(ref StationMetricsSnapshot metrics)
    {
        metrics.StressGhost = Math.Clamp(metrics.GhostCount * 1.5f, 0f, 10f);
        // Остаток счёта карго не считается кризисом: трата бюджета на закупки нормальна.
        metrics.StressEconomy = 0f;
        metrics.StressAnomaly = Math.Clamp(metrics.AnomaliesCount * 2f + metrics.ActiveArtifactsCount * 0.3f, 0f, 6f);
        metrics.StressAntagonist = Math.Clamp(metrics.AntagonistStressScore, 0f, 20f);
        metrics.StressErt = MathF.Min(10f, metrics.ActiveErtCount * 2f);

        var tiles = MathF.Max(100f, metrics.TotalStationTiles);
        var puddleDensity = MathF.Max(0f, metrics.PuddlesCount - 10f) / tiles;
        var trashDensity = MathF.Max(0f, metrics.TrashCount - 100f) / tiles;
        var footprintDensity = MathF.Max(0f, metrics.FootprintsCount - 200f) / tiles;
        metrics.StressMess = Math.Clamp(
            puddleDensity / 0.3f * 2f + trashDensity / 3f * 2f + footprintDensity / 6f,
            0f,
            5f);
    }

    private static float CalculateLegacyCrewStress(in StationMetricsSnapshot metrics)
    {
        const float commandPool = StationMetricsConfig.LegacyStressDeadMax * 0.4f;
        const float crewPool = StationMetricsConfig.LegacyStressDeadMax * 0.6f;

        var dead = MathF.Min(commandPool, metrics.DeadCommandCount * 6f) + MathF.Min(crewPool, metrics.DeadCrewCount * 2f);
        var atmosphere = Ratio(metrics.AtmosphereUnsafeRatio, 1f) * StationMetricsConfig.LegacyStressAtmosphereMax;
        var containment = metrics.ActiveContainmentBreach ? StationMetricsConfig.LegacyStressContainmentMax : 0f;
        var damage = Math.Clamp(
            metrics.AverageCrewDamage * StationMetricsConfig.StressDamageCoefficient,
            0f,
            StationMetricsConfig.LegacyStressDamageMax);

        return Math.Clamp(
            dead + atmosphere + containment + damage + metrics.StressPower + metrics.StressGhost
            + metrics.StressEconomy + metrics.StressAnomaly + metrics.StressMess + metrics.StressAntagonist
            + metrics.StressAlertLevel + metrics.StressErt,
            0f,
            StationMetricsConfig.StressMax);
    }

    private static float Ratio(float value, float scale)
    {
        return scale > 0f ? Math.Clamp(value / scale, 0f, 1f) : 0f;
    }
}
