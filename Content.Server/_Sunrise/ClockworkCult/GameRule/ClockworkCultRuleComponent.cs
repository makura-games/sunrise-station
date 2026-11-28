using Content.Shared._Sunrise.ClockworkCult;
using Content.Shared._Sunrise.FactionWorkshop;
using Content.Shared._Sunrise.TTS;
using Content.Shared.AlertLevel;
using Content.Shared.NPC.Prototypes;
using Robust.Shared.Audio;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Server._Sunrise.ClockworkCult.GameRule;

[RegisterComponent, AutoGenerateComponentPause]
public sealed partial class ClockworkCultRuleComponent : Component
{
    /// <summary>
    /// Текущая накопленная энергия Заводного культа.
    /// </summary>
    [DataField]
    public int ClockworkPower = 0;

    /// <summary>
    /// Целевое количество энергии культа для перехода к призыву Сердца.
    /// </summary>
    [DataField]
    public int PowerGoal = 2000;

    /// <summary>
    /// Целевое количество живых культистов для перехода к призыву Сердца.
    /// </summary>
    [DataField]
    public int CultistsGoal = 6;

    /// <summary>
    /// Целевое количество активных Маяков Вестника для перехода к призыву Сердца.
    /// </summary>
    [DataField]
    public int BeaconGoal = 3;

    /// <summary>
    /// Порог энергии для срабатывания Power Reveal.
    /// </summary>
    [DataField]
    public int RevealPowerThreshold = 1000;

    /// <summary>
    /// Порог количества культистов для срабатывания Crew Reveal.
    /// </summary>
    [DataField]
    public int RevealCrewThreshold = 4;

    /// <summary>
    /// Сработал ли Power Reveal (свечение рук у культистов).
    /// </summary>
    [DataField]
    public bool PowerRevealed;

    /// <summary>
    /// Сработал ли Crew Reveal (нимб и объявление ЦК).
    /// </summary>
    [DataField]
    public bool CrewRevealed;

    /// <summary>
    /// Применены ли визуальные эффекты Power Reveal к культистам.
    /// </summary>
    [DataField]
    public bool PowerVisualApplied;

    /// <summary>
    /// Применены ли визуальные эффекты Crew Reveal к культистам.
    /// </summary>
    [DataField]
    public bool CrewVisualApplied;

    /// <summary>
    /// Задержка между срабатыванием раскрытия и применением его визуального оверлея.
    /// </summary>
    [DataField]
    public TimeSpan RevealVisualDelay = TimeSpan.FromSeconds(20);

    /// <summary>
    /// Запланированное время применения визуалов Power Reveal.
    /// </summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan? PowerRevealVisualTime;

    /// <summary>
    /// Запланированное время применения визуалов Crew Reveal.
    /// </summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan? CrewRevealVisualTime;

    /// <summary>
    /// Время следующей периодической проверки прогресса стадий.
    /// </summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan NextUpdateTime;

    /// <summary>
    /// Интервал между периодическими проверками прогресса стадий.
    /// </summary>
    [DataField]
    public TimeSpan UpdateInterval = TimeSpan.FromSeconds(1);

    /// <summary>
    /// Достигнута ли и объявлена ли цель по энергии.
    /// </summary>
    [DataField]
    public bool PowerGoalReached = false;

    /// <summary>
    /// Достигнута ли и объявлена ли цель по маякам.
    /// </summary>
    [DataField]
    public bool BeaconGoalReached = false;

    /// <summary>
    /// Достигнута ли и объявлена ли цель по количеству культистов.
    /// </summary>
    [DataField]
    public bool CultistGoalReached = false;

    public List<(string Name, EntityCoordinates Coords)> RitualZones = new();

    /// <summary>
    /// Текущая стадия развития Заводного культа.
    /// </summary>
    [DataField]
    public ClockworkCultStage Stage = ClockworkCultStage.DemandsPower;

    /// <summary>
    /// Количество оставшихся небесных печатей на Сердце Ратвара.
    /// </summary>
    [DataField]
    public int RemainingSeals = 3;

    public EntityUid? ActiveHeart;

    public EntityUid? ActiveArk;

    /// <summary>
    /// Сущность пробуждённого Ратвара, отслеживаемая во время фазы апокалипсиса.
    /// </summary>
    public EntityUid? ActiveRatvar;

    /// <summary>
    /// Карта, на которой пробудился Ратвар (для привязки глобального эмбиента через SetMapAudio).
    /// </summary>
    public MapId ApocalypseMapId = MapId.Nullspace;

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
    public string ApocalypseParallax = "ClockworkRatvar";

    /// <summary>
    /// Голос TTS для озвучивания каноничной реплики пробуждения Ратвара от имени «???».
    /// </summary>
    [DataField]
    public ProtoId<TTSVoicePrototype> RatvarAnnounceVoice = "Sentrybot";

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
    public byte ApocalypseStage;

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

    /// <summary>
    /// Звук приветствия при обращении в Заводной культ.
    /// </summary>
    [DataField]
    public SoundSpecifier GreetingSound = new SoundPathSpecifier("/Audio/_Sunrise/ClockworkCult/clockcult.ogg");

    /// <summary>
    /// Звук пробуждения Ратвара.
    /// </summary>
    [DataField]
    public SoundSpecifier RiseSound = new SoundPathSpecifier("/Audio/_Sunrise/ClockworkCult/ratvar_rises.ogg");

    /// <summary>
    /// Звук срабатывания Power Reveal для культистов.
    /// </summary>
    [DataField]
    public SoundSpecifier? PowerRevealSound = new SoundPathSpecifier("/Audio/_Sunrise/ClockworkCult/ratvar_reveal.ogg");

    /// <summary>
    /// Звук срабатывания Crew Reveal для культистов.
    /// </summary>
    [DataField]
    public SoundSpecifier? CrewRevealSound = new SoundPathSpecifier("/Audio/_Sunrise/ClockworkCult/ratvar_reveal.ogg");

    /// <summary>
    /// Прототип предмета, выдаваемого при обращении в культ.
    /// </summary>
    [DataField]
    public EntProtoId? ConversionItem = "SunriseClockworkSlab";

    /// <summary>
    /// Идентификатор NPC-фракции культистов Ратвара.
    /// </summary>
    [DataField]
    public ProtoId<NpcFactionPrototype> ClockworkFactionId = "ClockworkCult";

    /// <summary>
    /// Идентификатор NPC-фракции экипажа, снимаемой при обращении в культ.
    /// </summary>
    [DataField]
    public ProtoId<NpcFactionPrototype> NanoTrasenFactionId = "NanoTrasen";

    /// <summary>
    /// Идентификатор фракционной мастерской культа Ратвара.
    /// </summary>
    [DataField]
    public ProtoId<SunriseFactionPrototype> WorkshopFactionId = "Clockwork";

    /// <summary>
    /// Базовая цель по энергии до масштабирования от численности экипажа.
    /// </summary>
    [DataField]
    public int BasePowerGoal = 120;

    /// <summary>
    /// Доля от PowerGoal, необходимая для срабатывания Power Reveal.
    /// </summary>
    [DataField]
    public float PowerRevealRatio = 0.67f;

    /// <summary>
    /// Доля от PowerGoal, списываемая при переходе к стадии NeedHeart.
    /// </summary>
    [DataField]
    public float NeedHeartPowerCostRatio = 0.6f;

    /// <summary>
    /// Количество ритуальных зон на станции, выбираемых для призыва Сердца Ратвара.
    /// </summary>
    [DataField]
    public int RitualZonesCount = 3;

    /// <summary>
    /// Минимальная цель по количеству активных Маяков Вестника.
    /// </summary>
    [DataField]
    public int MinBeaconGoal = 3;

    /// <summary>
    /// Минимальная цель по количеству живых культистов.
    /// </summary>
    [DataField]
    public int MinCultistsGoal = 2;

    /// <summary>
    /// Минимальный порог живых культистов для срабатывания Crew Reveal.
    /// </summary>
    [DataField]
    public int MinRevealCrewThreshold = 3;

    /// <summary>
    /// Порог численности экипажа, ниже которого применяется масштабирование для малого онлайна.
    /// </summary>
    [DataField]
    public int LowpopThreshold = 70;

    /// <summary>
    /// Прирост цели по энергии за каждого члена экипажа при малом онлайне.
    /// </summary>
    [DataField]
    public int LowpopPowerPerCrew = 26;

    /// <summary>
    /// Прирост цели по энергии за каждого члена экипажа при высоком онлайне.
    /// </summary>
    [DataField]
    public int HighpopPowerPerCrew = 18;

    /// <summary>
    /// Доля экипажа для срабатывания Crew Reveal при малом онлайне.
    /// </summary>
    [DataField]
    public float LowpopCrewRevealRatio = 0.35f;

    /// <summary>
    /// Доля экипажа для срабатывания Crew Reveal при высоком онлайне.
    /// </summary>
    [DataField]
    public float HighpopCrewRevealRatio = 0.25f;

    public int ClockerGoal
    {
        get => CultistsGoal;
        set => CultistsGoal = value;
    }

    public bool IsRevealed => PowerRevealed || CrewRevealed;

    public bool HasRisen => Stage == ClockworkCultStage.HasRisen;
}

public enum ClockworkApocalypseOutcome : byte
{
    None,
    Averted,
    Completed,
    Cancelled,
}
