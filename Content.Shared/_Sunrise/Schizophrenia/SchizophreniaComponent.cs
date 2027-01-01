using Content.Shared._Sunrise.Schizophrenia;
using Content.Shared._Sunrise.TTS;
using Content.Shared.FixedPoint;
using Content.Shared.Nutrition;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, AutoGenerateComponentPause]
public sealed partial class SchizophreniaComponent : Component
{
    /// <summary>
    /// Ссылка на прототип со всеми балансовыми настройками, звуками и радиусами.
    /// </summary>
    [DataField, AutoNetworkedField]
    public ProtoId<SchizophreniaPrototype> Config = "DefaultSchizophrenia";

    #region Текущая стадия и лечение
    [DataField, AutoNetworkedField]
    public short SeverityStage;

    [DataField]
    public int EctShocksApplied;

    [AutoPausedField]
    public TimeSpan LastSuppressionEndTime;

    [DataField, AutoPausedField]
    public TimeSpan NextStageIncreaseTime;

    [DataField, AutoPausedField]
    public TimeSpan NextSocialSymptomTime;

    [DataField]
    public TimeSpan NextTreatmentTickTime;
    #endregion

    #region Таймеры и прогресс эпизодов
    [DataField, AutoPausedField]
    public TimeSpan NextLightEpisodeTime;

    [DataField, AutoPausedField]
    public TimeSpan NextMediumEpisodeTime;

    [DataField, AutoPausedField]
    public TimeSpan NextHeavyEpisodeTime;

    [DataField, AutoPausedField]
    public TimeSpan ActiveHallucinationEndTime;

    [DataField]
    public HashSet<HallucinationType> TriggeredOneTimeEvents = new();

    [DataField]
    public HashSet<int> UsedBrainTickleVariants = new();

    [DataField, AutoNetworkedField]
    public ushort PersonalVisibilityLayer;
    #endregion

    #region Активные состояния отдельных ивентов
    [DataField, AutoPausedField]
    public TimeSpan SameFaceEndTime;

    [DataField]
    public ProtoId<TTSVoicePrototype>? SameFaceVoiceId;

    public bool IsSpawningCultistAbduction;
    public FixedPoint2? SavedWakeThreshold;

    [DataField]
    public bool WasSleepingBeforeAbduction;

    [DataField, AutoPausedField]
    public TimeSpan NextCultistAbductionCheckTime;

    [DataField, AutoPausedField, AutoNetworkedField]
    public TimeSpan CultistAbductionEndTime;
    #endregion

    #region Вкусы (клиентское предсказание)
    [DataField, AutoNetworkedField]
    public ProtoId<FlavorPrototype>? NextHallucinationFlavor;

    public bool NeedsFlavorReroll;
    #endregion
}
/// <summary>
/// Типы галлюцинаций при шизофрении.
/// </summary>
[Serializable, NetSerializable]
public enum HallucinationType : byte
{
    SpaceTeleport,
    EnemyAppear,
    FakeSuicide,
    VoiceInHead,
    CritterAttack,
    FakeSpeech,
    EyeInterface,
    RusherPhantom,
    TeslaApproach,
    PhantomAirlockSteps,
    SpeechReplace,
    BrainTickle,
    BloodyCorpses,
    CultistAbduction,
    SameFace,
    ShadowStalker,
    ShadowStalkerCaught
}

/// <summary>
/// Сетевое событие, отправляемое с сервера конкретному клиенту для запуска галлюцинации.
/// </summary>
[Serializable, NetSerializable]
public sealed partial class SchizophreniaHallucinationEvent(
    HallucinationType type,
    NetEntity target,
    float duration = 0f,
    string? customText = null,
    int variant = 0,
    NetEntity? templateEntity = null,
    EntProtoId? templatePrototype = null) : EntityEventArgs
{
    public HallucinationType Type = type;
    public NetEntity Target = target;
    public float Duration = duration;
    public string? CustomText = customText;
    public int Variant = variant;
    public NetEntity? TemplateEntity = templateEntity;
    public EntProtoId? TemplatePrototype = templatePrototype;
}

/// <summary>
/// Действия администратора в окне управления шизофренией.
/// </summary>
[Serializable, NetSerializable]
public enum SchizophreniaAdminAction : byte
{
    Toggle,
    StageDown,
    StageUp,
    Trigger
}

/// <summary>
/// Единое сетевое событие от клиента администратора для управления шизофренией цели.
/// </summary>
[Serializable, NetSerializable]
public sealed partial class SchizophreniaAdminActionEvent(
    NetEntity target,
    SchizophreniaAdminAction action,
    HallucinationType type = default,
    string? customText = null) : EntityEventArgs
{
    public NetEntity Target = target;
    public SchizophreniaAdminAction Action = action;
    public HallucinationType Type = type;
    public string? CustomText = customText;
}
