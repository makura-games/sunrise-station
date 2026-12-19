using Robust.Shared.Map;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;
using Content.Shared._Sunrise.ClockworkCult;
using Content.Shared._Sunrise.FactionWorkshop;
using Content.Shared.NPC.Prototypes;
using Robust.Shared.Audio;
using Robust.Shared.Prototypes;

namespace Content.Server._Sunrise.ClockworkCult.GameRule;

[RegisterComponent, AutoGenerateComponentPause]
public sealed partial class ClockworkCultRuleComponent : Component
{
    public const float DefaultMinimumRitualPressure = 20f;
    public const float DefaultZoneSectorSize = 20f;

    /// <summary>Личные цели, выдаваемые разуму заводного культиста этого правила.</summary>
    [DataField]
    public List<EntProtoId> Objectives =
    [
        "SunriseClockworkPowerObjective",
        "SunriseClockworkCultistsObjective",
        "SunriseClockworkBeaconsObjective",
        "SunriseClockworkHeartObjective",
        "SunriseClockworkSealsObjective",
        "SunriseClockworkRatvarObjective",
    ];

    /// <summary>Единый радиус зоны призыва в метрах.</summary>
    [DataField]
    public float RitualZoneRadius = 10f;

    /// <summary>Размер сектора поиска зоны в метрах.</summary>
    [DataField]
    public float ZoneSectorSize = DefaultZoneSectorSize;

    /// <summary>Минимальное безопасное давление зоны.</summary>
    [DataField]
    public float MinimumRitualPressure = DefaultMinimumRitualPressure;

    /// <summary>Число членов экипажа на один требуемый маяк.</summary>
    [DataField]
    public int CrewPerBeaconGoal = 10;

    /// <summary>Число членов экипажа на одного требуемого культиста.</summary>
    [DataField]
    public int CrewPerCultistGoal = 10;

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

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan RefreshGoalsAt;

    public bool GoalsInitialized;
    public bool GoalsRefreshed;
    public readonly HashSet<EntityUid> CountedMinds = new();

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

    /// <summary>Секторные кандидаты, которые можно заменить именованными отсеками.</summary>
    public HashSet<(string Name, EntityCoordinates Coords)> RitualSectorCandidates = new();

    /// <summary>
    /// Текущая стадия развития Заводного культа.
    /// </summary>
    [DataField]
    public ClockworkCultStage Stage = ClockworkCultStage.DemandsPower;

    /// <summary>
    /// Количество оставшихся небесных печатей на Сердце Ратвара.
    /// </summary>
    [DataField]
    public int RemainingSeals = Content.Shared._Sunrise.ClockworkCult.Components.ClockworkParts.Types.Count;

    public EntityUid? ActiveHeart;

    public EntityUid? ActiveArk;

    /// <summary>
    /// Сущность пробуждённого Ратвара, отслеживаемая во время фазы апокалипсиса.
    /// </summary>
    public EntityUid? ActiveRatvar;

    /// <summary>
    /// Звук срабатывания Power Reveal для культистов.
    /// </summary>
    [DataField]
    public SoundSpecifier? PowerRevealSound = new SoundPathSpecifier("/Audio/_Sunrise/ClockworkCult/i_see_you2.ogg");

    /// <summary>
    /// Звук срабатывания Crew Reveal для культистов.
    /// </summary>
    [DataField]
    public SoundSpecifier? CrewRevealSound = new SoundPathSpecifier("/Audio/_Sunrise/ClockworkCult/im_here1.ogg");

    public EntityUid? RevealAudioStream;
    public SoundSpecifier? PendingRevealSound;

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
    /// Доля от PowerGoal, списываемая однократно при выполнении цели энергии.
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

    public bool IsRevealed => PowerRevealed || CrewRevealed;

    public bool HasRisen => Stage == ClockworkCultStage.HasRisen;
}

/// <summary>Единая выборка живых разумов для целей и объявления ЦК.</summary>
public readonly record struct ClockworkCrewCount(int Total, int Cultists)
{
    public int CultistPercent => Total == 0 ? 0 : (int)Math.Round(100d * Cultists / Total);
}

public enum ClockworkApocalypseOutcome : byte
{
    None,
    Averted,
    Completed,
    Cancelled,
}
