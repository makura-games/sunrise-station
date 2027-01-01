using Robust.Shared.Prototypes;

namespace Content.Shared._Sunrise.Storyteller.Prototypes;

/// <summary>
/// Prototype for storyteller type configuration (Calm, Classic, Insane).
/// Allows easy YAML configuration of budget modification speed, maximum budget, and pacing durations.
/// </summary>
[Prototype]
public sealed partial class StorytellerTypePrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField]
    public float BudgetModifier = 1f;

    [DataField]
    public float MaxBudgetModifier = 1f;

    /// <summary>
    /// Типы угроз, запрещённые для данного типа Рассказчика.
    /// </summary>
    [DataField]
    public HashSet<StorytellerThreatType> BlockedThreatTypes = new();

    /// <summary>
    /// Конкретные ID событий, разрешённые для данного типа Рассказчика даже при блокировке их <see cref="StorytellerThreatType"/>.
    /// </summary>
    [DataField]
    public HashSet<string> AllowedEvents = new();

    /// <summary>
    /// Конкретные ID событий, запрещённые для данного типа Рассказчика. Приоритетнее <see cref="AllowedEvents"/>.
    /// </summary>
    [DataField]
    public HashSet<string> BlockedEvents = new();

    [DataField]
    public float DurationMultiplier = 1f;

    // Stage Durations (in minutes)
    [DataField]
    public float RelaxationMinMinutes = 20f;
    [DataField]
    public float RelaxationMaxMinutes = 40f;

    [DataField]
    public float BuildUpMinMinutes = 15f;
    [DataField]
    public float BuildUpMaxMinutes = 30f;

    [DataField]
    public float PeakMinMinutes = 12f;
    [DataField]
    public float PeakMaxMinutes = 24f;

    [DataField]
    public float RecoveryMinMinutes = 10f;
    [DataField]
    public float RecoveryMaxMinutes = 20f;

    // Cooldowns (in minutes)
    [DataField]
    public float GlobalEventCooldownMinutes = 1f;

    [DataField]
    public float HelpfulEventCooldownMinutes = 5f;

    [DataField]
    public float NeutralEventCooldownMinutes = 3f;

    [DataField]
    public float MajorEventCooldownMinutes = 3f;

    /// <summary>
    /// Шанс запуска крупного события в каждом тике фазы Peak.
    /// </summary>
    [DataField]
    public float MajorEventPeakChance = 0.33f;

    /// <summary>
    /// Максимальный остаток MajorThreatBudget после запуска MajorAntag-события.
    /// </summary>
    [DataField]
    public float? MaxMajorBudgetCarryover;

    // Station strength normalization: value at which a component reaches its cap (see StationMetricsFormulas).
    [DataField]
    public float StrengthArmedCrewCoefficient = 10f;
    [DataField]
    public float StrengthSecurityCoefficient = 15f;
    [DataField]
    public float StrengthCargoFullScale = 200_000f;
    /// <summary>
    /// Denominator for technology strength. Zero uses the weighted sum of all technologies in the content pack.
    /// </summary>
    [DataField]
    public float StrengthTechnologyFullScale;
    [DataField]
    public float StrengthMaterialsFullScale = 50_000f;
}
