namespace Content.Server._Sunrise.StationMetrics;

/// <summary>
/// Снимок состояния основной станции: сырые показатели, сигналы для игровых решений и диагностика.
/// </summary>
public struct StationMetricsSnapshot
{
    // Игроки и ростер
    public int TotalPlayers;
    public int AliveCount;
    public int AliveCrewCount;
    public int DeadCount;
    public int GhostCount;
    public int SecurityCount;
    public int CrewRosterCount;
    public int RosterCommandCount;
    public int RosterCrewCount;
    public int DeadCommandCount;
    public int DeadCrewCount;
    public IReadOnlyDictionary<string, int> CrewDistribution;
    public float PlayerJoinRate;
    public float PlayerLeaveRate;
    public int AvailableGhostRoles;

    // Окружение
    public float AtmosphereUnsafeRatio;
    public float PowerGridDeficitRatio;
    public int TotalStationTiles;
    public float AverageCrewDamage;

    // Удержание
    public bool SingularityActive;
    public bool SingularityContained;
    public bool TeslaActive;
    public bool TeslaContained;

    // Угрозы и беспорядок
    public int ActiveAntagonistCount;
    public int LoudAntagonistCount;
    public int SilentAntagonistCount;
    public float AntagonistStressScore;
    public float LoudAntagonistStressScore;
    public float SilentAntagonistStressScore;
    public int AnomaliesCount;
    public int ActiveArtifactsCount;
    public int PuddlesCount;
    public int FootprintsCount;
    public int TrashCount;

    // Экономика и исследования
    public int CargoBalance;
    public int CargoSpentTotal;
    public int SciencePoints;
    public float ResearchStorytellerScore;
    public int UnlockedTechnologyCount;
    public int TotalTechnologyCount;
    public float MaxResearchStorytellerScore;
    public float MaterialStrengthScore;

    // Вооружение, техника и спецсилы
    public int CrewWeaponCount;
    public float ArmedCrewScore;

    /// <summary>
    /// Все живые сотрудники отдела спецопераций, включая CBURN и DeathSquad.
    /// </summary>
    public int ActiveErtCount;
    public int ActiveErtHelpfulCount;
    public int ActiveDeathSquadCount;
    public int ActiveCburnCount;
    public int StationCombatMechCount;
    public int StationUtilityMechCount;
    public int HostileMechCount;
    public float MechCombatScore;
    public int LoyalBorgCount;
    public int LoyalAiCount;
    public int HostileSiliconCount;
    public float SiliconCombatScore;

    /// <summary>
    /// Показатели без учёта бойцов спецопераций, чтобы вызов ОБР не менял стресс и силу станции.
    /// </summary>
    public StationDecisionInputs Decision;

    // Итоговые сигналы решений
    public float CrewStress;
    public float StressDead;
    public float StressAtmosphere;
    public float StressPower;
    public float StressContainment;
    public float StressDamage;
    public float StressLoudAntagonist;

    public float StationStrength;
    public float StrengthSecurity;
    public float StrengthArmedCrew;
    public float StrengthMechs;
    public float StrengthSilicons;
    public float StrengthTechnology;
    public float StrengthMaterials;

    // Диагностика: на решения Рассказчика не влияет
    public float LegacyCrewStress;
    public float StressAntagonist;
    public float StressAlertLevel;
    public float StressAnomaly;
    public float StressMess;
    public float StressGhost;
    public float StressEconomy;
    public float StressErt;
    public float LegacyStationStrength;
    public float StrengthCargo;

    /// <summary>
    /// Сингулярность или тесла вырвалась из удержания.
    /// </summary>
    public readonly bool ActiveContainmentBreach =>
        SingularityActive && !SingularityContained || TeslaActive && !TeslaContained;
}

/// <summary>
/// Очищенные и сглаженные входные данные новых формул стресса и силы.
/// </summary>
public struct StationDecisionInputs
{
    public int AliveCount;
    public int AliveCrewCount;
    public int RosterCommandCount;
    public int RosterCrewCount;
    public int DeadCommandCount;
    public int DeadCrewCount;
    public float AverageCrewDamage;

    /// <summary>
    /// Оценка вооружённого экипажа, сглаженная EMA.
    /// </summary>
    public float ArmedCrewScore;

    /// <summary>
    /// Оценка мехов станции, сглаженная EMA.
    /// </summary>
    public float MechScore;

    /// <summary>
    /// Оценка лояльных синтетиков станции, сглаженная EMA.
    /// </summary>
    public float SiliconScore;

    /// <summary>
    /// Максимальная за раунд оценка технологий.
    /// </summary>
    public float TechnologyScore;

    /// <summary>
    /// Затухающий максимум оценки материалов.
    /// </summary>
    public float MaterialScore;
}
