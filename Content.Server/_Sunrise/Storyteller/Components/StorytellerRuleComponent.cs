using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;
using Robust.Shared.Prototypes;

namespace Content.Server._Sunrise.Storyteller.Components;

/// <summary>
/// Core component attached to the active Storyteller gamerule. Tracks stress, pacing states, threat budgets, and timers.
/// </summary>
[RegisterComponent, AutoGenerateComponentPause]
public sealed partial class StorytellerRuleComponent : Component
{
    /// <summary>
    /// Вероятность (0..1) запуска правила Secret на старте раунда.
    /// </summary>
    [DataField]
    public float RoundstartSecretChance = 0f;

    /// <summary>
    /// Прототип правила Secret, запускаемого при старте раунда.
    /// </summary>
    [DataField]
    public EntProtoId RoundstartSecretRule = "Secret";

    /// <summary>
    /// The current stress rating of the crew (0 to 100).
    /// </summary>
    [DataField, ViewVariables(VVAccess.ReadWrite)]
    public float CrewStress = 0f;

    /// <summary>
    /// Current threat budget available to spend on challenging events.
    /// </summary>
    [DataField, ViewVariables(VVAccess.ReadWrite)]
    public float ThreatBudget = 20f;

    /// <summary>
    /// Current major threat budget available to spend on major antag/calm events.
    /// </summary>
    [DataField, ViewVariables(VVAccess.ReadWrite)]
    public float MajorThreatBudget = 30f;

    /// <summary>
    /// Maximum threat budget the storyteller can accumulate.
    /// </summary>
    [DataField, ViewVariables(VVAccess.ReadWrite)]
    public float MaxThreatBudget = 250f;

    /// <summary>
    /// How much threat budget is generated per second by default.
    /// </summary>
    [DataField, ViewVariables(VVAccess.ReadWrite)]
    public float BaseBudgetPerSecond = 0.08f;

    /// <summary>
    /// Current pacing state.
    /// </summary>
    [DataField, ViewVariables(VVAccess.ReadWrite)]
    public StorytellerPacingState PacingState { get; set; } = StorytellerPacingState.BuildUp;

    /// <summary>
    /// The timestamp when the storyteller should evaluate the station state next.
    /// </summary>
    [AutoPausedField, ViewVariables(VVAccess.ReadWrite)]
    public TimeSpan NextCheckTime;

    /// <summary>
    /// Last timestamp when any event was triggered.
    /// </summary>
    [AutoPausedField, ViewVariables(VVAccess.ReadWrite)]
    public TimeSpan LastAnyEventTime;

    /// <summary>
    /// Last timestamp when a Helpful event was triggered.
    /// </summary>
    [AutoPausedField, ViewVariables(VVAccess.ReadWrite)]
    public TimeSpan LastHelpfulEventTime;

    /// <summary>
    /// Last timestamp when a Neutral event was triggered.
    /// </summary>
    [AutoPausedField, ViewVariables(VVAccess.ReadWrite)]
    public TimeSpan LastNeutralEventTime;

    /// <summary>
    /// Last timestamp when a Major event (MajorAntag or MajorCalm) was triggered.
    /// </summary>
    [AutoPausedField, ViewVariables(VVAccess.ReadWrite)]
    public TimeSpan LastMajorEventTime;

    /// <summary>
    /// Cooldown between Major events (in minutes).
    /// </summary>
    [DataField, ViewVariables(VVAccess.ReadWrite)]
    public float MajorEventCooldownMinutes = 3f;

    /// <summary>
    /// Last timestamp when a warning about events being disabled was logged.
    /// </summary>
    [AutoPausedField, ViewVariables(VVAccess.ReadWrite)]
    public TimeSpan LastDisabledWarningTime;

    /// <summary>
    /// Global cooldown between any storyteller events (in minutes).
    /// </summary>
    [DataField, ViewVariables(VVAccess.ReadWrite)]
    public float GlobalEventCooldownMinutes = 1f;

    /// <summary>
    /// Cooldown between Helpful events (in minutes).
    /// </summary>
    [DataField, ViewVariables(VVAccess.ReadWrite)]
    public float HelpfulEventCooldownMinutes = 5f;

    /// <summary>
    /// Cooldown between Neutral events (in minutes).
    /// </summary>
    [DataField, ViewVariables(VVAccess.ReadWrite)]
    public float NeutralEventCooldownMinutes = 3f;

    /// <summary>
    /// The timestamp when the current pacing state is scheduled to transition.
    /// </summary>
    [AutoPausedField, ViewVariables(VVAccess.ReadWrite)]
    public TimeSpan StateTransitionTime;

    /// <summary>
    /// Game rules executed by the storyteller that are currently active.
    /// </summary>
    [DataField, ViewVariables(VVAccess.ReadOnly)]
    public List<EntityUid> ActiveStorytellerRules = new();

    /// <summary>
    /// Historical list of rules triggered by the storyteller during this round.
    /// </summary>
    [DataField, ViewVariables(VVAccess.ReadOnly)]
    public List<string> EventHistory = new();

    /// <summary>
    /// The active type of the storyteller.
    /// </summary>
    [DataField, ViewVariables(VVAccess.ReadWrite)]
    public StorytellerType StorytellerType { get; set; } = StorytellerType.Classic;

    /// <summary>
    /// The configured storyteller type from the game rule entity.
    /// If set, this type will be used instead of the default.
    /// </summary>
    [DataField("storyTellerType")]
    public StorytellerType? ConfiguredStorytellerType;

    /// <summary>
    /// Ожидает ли запуска единственное за текущий цикл фаз событие MajorCalm.
    /// </summary>
    [ViewVariables(VVAccess.ReadWrite)]
    public bool MajorCalmPending;

    /// <summary>
    /// Время, с которого разрешён запуск MajorCalm в текущем цикле.
    /// </summary>
    [AutoPausedField, ViewVariables(VVAccess.ReadWrite)]
    public TimeSpan NextMajorCalmTime;

    /// <summary>
    /// За сколько минут вес повторившегося Neutral/MinorCalm восстанавливается полностью. Ноль отключает затухание.
    /// </summary>
    [DataField, ViewVariables(VVAccess.ReadWrite)]
    public float RepeatRecoveryMinutes = 60f;

    /// <summary>
    /// Множитель веса события сразу после его запуска.
    /// </summary>
    [DataField, ViewVariables(VVAccess.ReadWrite)]
    public float RepeatMinWeight = 0.1f;
}

public enum StorytellerPacingState
{
    Relaxation, // 0 - Peace and quiet. Only minor positive/neutral events.
    BuildUp,    // 1 - Growing tension. Minor and major calm events, minor antags.
    Peak,       // 2 - Climax. Major threats active. No new major threats spawned.
    Recovery    // 3 - Post-threat recovery. Silent or helpful events only.
}

public enum StorytellerType
{
    Calm,
    Classic,
    Insane
}

