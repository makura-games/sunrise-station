using Robust.Shared.Audio;
using Content.Shared._Sunrise.WorldConversion;
using Robust.Shared.Prototypes;
using Content.Shared._Sunrise.TTS;
using Content.Shared.AlertLevel;
using Robust.Shared.Map;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Server._Sunrise.ClockworkCult.GameRule;

public sealed partial class ClockworkCultRuleComponent
{
    public const string DefaultApocalypseParallax = "ClockworkRatvar";
    public static readonly ProtoId<TTSVoicePrototype> DefaultRatvarAnnounceVoice = "Dota2Abaddon";
    public const string DefaultRatvarSpeechEffect = "ratvar";

    /// <summary>Оформление и последствия финальной волны.</summary>
    [DataField]
    public ProtoId<WorldConversionWavePrototype> ConversionWave = "SunriseRatvarWave";

    /// <summary>Звук соответствующей стадии ритуала.</summary>
    [DataField]
    public SoundSpecifier ApocalypsePowerOffSound = new SoundPathSpecifier("/Audio/Effects/gateway_off.ogg");

    /// <summary>Звук соответствующей стадии ритуала.</summary>
    [DataField]
    public SoundSpecifier ApocalypseChargeSound = new SoundPathSpecifier("/Audio/_Sunrise/ClockworkCult/ratvar_rises.ogg", AudioParams.Default);

    /// <summary>Звук соответствующей стадии ритуала.</summary>
    [DataField]
    public SoundSpecifier RatvarApocalypseReturnLoopSound = new SoundPathSpecifier("/Audio/Ambience/ambireebe3.ogg", AudioParams.Default.WithLoop(true).WithVolume(-26f));

    /// <summary>Звук соответствующей стадии ритуала.</summary>
    [DataField]
    public SoundSpecifier RatvarApocalypseLoopSound = new SoundPathSpecifier("/Audio/Ambience/ambireebe3.ogg", AudioParams.Default.WithLoop(true).WithVolume(-4f));

    /// <summary>Задержка конца раунда после пробуждения.</summary>
    [DataField]
    public TimeSpan PostAwakeningRoundEndDelay = TimeSpan.FromMinutes(3);

    /// <summary>Громкость объявления Ратвара.</summary>
    [DataField]
    public float TtsVolumeModifier = 3.0f;

    /// <summary>
    /// Карта, на которой пробудился Ратвар (для привязки глобального эмбиента через SetMapAudio).
    /// </summary>
    public MapId ApocalypseMapId = MapId.Nullspace;

    /// <summary>Начало финальной волны необратимо фиксирует победу культа.</summary>
    public bool VictorySecured;

    public readonly Dictionary<EntityUid, ProtoId<AlertLevelPrototype>> ApocalypseAlertOverrides = new();
    public string? PreviousParallax;
    public bool ParallaxChanged;
    public EntityUid? AwakeningStream;
    public EntityUid? RevealStream;

    /// <summary>
    /// Глобальный зацикленный аудиопоток эмбиента Риба на время фазы апокалипсиса.
    /// </summary>
    public EntityUid? ApocalypseAmbientStream;

    /// <summary>
    /// Глобальный аудиопоток энергетической зарядки перед запуском финальной волны.
    /// </summary>
    public EntityUid? ApocalypseChargeStream;

    /// <summary>
    /// Запущена ли фаза звуковой зарядки перед финальной волной.
    /// </summary>
    public bool ApocalypseChargeStarted;

    /// <summary>
    /// Включена ли финальная секунда полной тишины перед запуском волны.
    /// </summary>
    public bool ApocalypseSilenceApplied;

    /// <summary>
    /// Возвращён ли глобальный эмбиент под катящуюся финальную волну.
    /// </summary>
    public bool ApocalypseAmbientReturned;

    /// <summary>
    /// Следующее время обновления параметров громкости/питча глобальных аудиопотоков апокалипсиса.
    /// </summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan NextApocalypseAudioUpdate = TimeSpan.Zero;

    /// <summary>
    /// Задержка до первого объявления ЦК после пробуждения Ратвара.
    /// </summary>
    [DataField]
    public float ApocalypseStage1Delay = 10f;

    /// <summary>
    /// Задержка до включения кода Дельта и второго объявления ЦК.
    /// </summary>
    [DataField]
    public float ApocalypseDeltaDelay = 50f;

    /// <summary>
    /// Задержка до начала финальной кульминации после пробуждения Ратвара.
    /// </summary>
    [DataField]
    public float ApocalypseClimaxDelay = 90f;

    /// <summary>
    /// За сколько секунд до волны начинается звуковая зарядка.
    /// </summary>
    [DataField]
    public float ApocalypseChargeLeadTime = 15.14f;

    /// <summary>
    /// За сколько секунд до волны начинается плавное затухание глобального эмбиента.
    /// </summary>
    [DataField]
    public float ApocalypseAmbientFadeLeadTime = 15.0f;

    /// <summary>
    /// За сколько секунд до волны глобальный эмбиент полностью затухает и останавливается.
    /// </summary>
    [DataField]
    public float ApocalypseAmbientFadeEndLeadTime = 1.5f;

    /// <summary>
    /// Длительность полной глобальной тишины непосредственно перед запуском волны.
    /// </summary>
    [DataField]
    public float ApocalypseSilenceDuration = 1.0f;

    /// <summary>
    /// Задержка начала восстановления общего звука после запуска финальной волны.
    /// </summary>
    [DataField]
    public float ApocalypseAudioRestoreDelay = 1.0f;

    /// <summary>
    /// Длительность плавного восстановления общего звука после паузы тишины.
    /// </summary>
    [DataField]
    public float ApocalypseAudioRestoreDuration = 4.0f;

    /// <summary>
    /// Смещение от старта кульминации до плавного возврата глобального эмбиента.
    /// </summary>
    [DataField]
    public float ApocalypseAmbientReturnOffset = 2.0f;

    /// <summary>
    /// Длительность финальной кульминации до завершения раунда.
    /// </summary>
    [DataField]
    public float ApocalypseClimaxDuration = 22f;

    /// <summary>
    /// Смещение от старта кульминации до запуска расширяющейся круговой волны конвертации станции.
    /// </summary>
    [DataField]
    public float ApocalypseClimaxWaveOffset = 0f;

    /// <summary>
    /// Смещение от старта кульминации до пика золотой вспышки.
    /// </summary>
    [DataField]
    public float ApocalypseClimaxFlashOffset = 8.5f;

    /// <summary>
    /// Уровень угрозы станции, устанавливаемый на втором этапе фазы апокалипсиса.
    /// </summary>
    [DataField]
    public ProtoId<AlertLevelPrototype> ApocalypseAlertLevel = "DeltaNuke";

    /// <summary>
    /// Прототип параллакса карты, устанавливаемый при пробуждении Ратвара.
    /// </summary>
    [DataField]
    public string ApocalypseParallax = DefaultApocalypseParallax;

    /// <summary>
    /// Голос TTS для озвучивания каноничной реплики пробуждения Ратвара от имени «???».
    /// </summary>
    [DataField]
    public ProtoId<TTSVoicePrototype> RatvarAnnounceVoice = DefaultRatvarAnnounceVoice;

    [DataField]
    public string RatvarSpeechEffect = DefaultRatvarSpeechEffect;

    /// <summary>
    /// Активна ли в данный момент последовательность фазы апокалипсиса после пробуждения Ратвара.
    /// </summary>
    [DataField]
    public bool ApocalypseActive;

    /// <summary>
    /// Время начала фазы апокалипсиса (момент спавна Ратвара).
    /// </summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan ApocalypseStartTime = TimeSpan.Zero;

    /// <summary>
    /// Текущий шаг фазы апокалипсиса (0 — неактивно, 1..6 — активные этапы, 7 — завершено).
    /// </summary>
    [DataField]
    public ClockworkApocalypseStage ApocalypseStage;

    /// <summary>
    /// Итог последовательности; завершённая стадия сама по себе не означает победу Ратвара.
    /// </summary>
    public ClockworkApocalypseOutcome ApocalypseOutcome;

    public bool ApocalypseConversionStarted;

    /// <summary>
    /// Время старта финальной кульминации.
    /// </summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan ApocalypseClimaxStartTime = TimeSpan.Zero;

}

/// <summary>
/// Последовательные этапы апокалипсиса, принадлежащие правилу раунда.
/// </summary>
public enum ClockworkApocalypseStage : byte
{
    Inactive,
    Presence,
    Warning,
    Delta,
    Climax,
    Wave,
    Flash,
    Finished,
}
