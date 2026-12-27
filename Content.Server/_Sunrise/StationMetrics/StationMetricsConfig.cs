namespace Content.Server._Sunrise.StationMetrics;

/// <summary>
/// Константы формул стресса экипажа и силы станции. Периодичность и сглаживание настраиваются через CVar <c>station_metrics.*</c>.
/// </summary>
public static class StationMetricsConfig
{
    // Стресс экипажа
    public const float StressMax = 100f;
    public const float StressDeadMax = 45f;
    public const float StressDeadFullShare = 0.50f;
    public const float StressDeadCommandShare = 0.4f;
    public const float StressAtmosphereMax = 25f;
    public const float StressAtmosphereFullRatio = 0.40f;
    public const float StressLoudAntagonistMax = 15f;
    public const float StressPowerMax = 10f;
    public const float StressPowerDeadZone = 0.10f;
    public const float StressPowerFullRatio = 0.50f;
    public const float StressContainmentMax = 40f;
    public const float StressDamageMax = 10f;
    public const float StressDamageCoefficient = 0.4f;

    // Сила станции
    public const float StrengthMax = 100f;
    public const float StrengthSecurityMax = 35f;
    public const float StrengthArmedCrewMax = 25f;
    public const float StrengthMechsMax = 15f;
    public const float StrengthSiliconsMax = 15f;
    public const float StrengthTechnologyMax = 10f;

    // Вклад лояльных синтетиков в силу станции
    public const float SiliconAiScore = 5f;
    public const float SiliconUtilityBorgScore = 0.75f;
    public const float SiliconCombatBorgScore = 1.5f;

    /// <summary>
    /// Доля живых игроков, которую должна составлять СБ для максимальной оценки на высоком онлайне.
    /// </summary>
    public const float SecurityAliveShare = 0.20f;

    // Вклад одного меха в силу станции
    public const float MechUtilityMinScore = 0.5f;
    public const float MechUtilityMaxScore = 1f;
    public const float MechCombatMinScore = 4f;
    public const float MechCombatIntegrityBonus = 1f;
    public const float MechCombatExtraModuleBonus = 0.5f;
    public const int MechCombatMaxExtraModules = 2;
    public const float MechIntegrityLow = 250f;
    public const float MechIntegrityHigh = 500f;

    // Старые формулы, сохранённые для сравнения кривых
    public const float LegacyStressDeadMax = 35f;
    public const float LegacyStressAtmosphereMax = 35f;
    public const float LegacyStressContainmentMax = 10f;
    public const float LegacyStressDamageMax = 15f;
    public const float LegacyStrengthArmedCrewMax = 25f;
    public const float LegacyStrengthSecurityMax = 25f;
    public const float LegacyStrengthCargoMax = 15f;
    public const float LegacyStrengthTechnologyMax = 20f;
    public const float LegacyStrengthMaterialsMax = 15f;
}

/// <summary>
/// Значения, при которых компоненты силы станции достигают своего максимума.
/// </summary>
/// <param name="ArmedCrew">Оценка вооружённого экипажа.</param>
/// <param name="Security">Число живых сотрудников СБ.</param>
/// <param name="Cargo">Баланс карго (только для старой формулы).</param>
/// <param name="Technology">Оценка технологий, ноль означает весь каталог технологий.</param>
/// <param name="Materials">Оценка запасов материалов.</param>
public readonly record struct StationStrengthScales(
    float ArmedCrew,
    float Security,
    float Cargo,
    float Technology,
    float Materials)
{
    /// <summary>
    /// Масштабы, не зависящие от типа Рассказчика. Используются для метрик <c>ss14_station_*</c>.
    /// </summary>
    public static readonly StationStrengthScales Default = new(10f, 15f, 200_000f, 0f, 50_000f);
}
