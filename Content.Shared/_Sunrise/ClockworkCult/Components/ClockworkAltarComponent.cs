using Content.Shared.Humanoid.Prototypes;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared._Sunrise.Soul;
using Robust.Shared.Audio;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared._Sunrise.ClockworkCult.Components;

[RegisterComponent, AutoGenerateComponentPause]
public sealed partial class ClockworkAltarComponent : Component
{
    [DataField]
    public HashSet<ProtoId<SpeciesPrototype>> ExcludedSpecies = [];

    /// <summary>Радиус поиска сущностей при расчистке.</summary>
    [DataField]
    public float HeartClearanceSearchRange = 2.2f;

    /// <summary>Полуразмер освобождаемого квадрата.</summary>
    [DataField]
    public float HeartClearanceHalfExtent = 1.85f;

    /// <summary>Дальность отбрасывания.</summary>
    [DataField]
    public float HeartClearanceThrowDistance = 1.5f;

    /// <summary>Скорость отбрасывания.</summary>
    [DataField]
    public float HeartClearanceThrowSpeed = 5f;

    /// <summary>Длительность сбивания при призыве.</summary>
    [DataField]
    public TimeSpan HeartClearanceKnockdownDuration = TimeSpan.FromSeconds(6);

    /// <summary>Дальность взаимодействия для призыва Сердца.</summary>
    [DataField]
    public float SummonInteractionRange = 2.5f;
    /// <summary>Общий предел лечения отдельно для каждой группы урона.</summary>
    [DataField]
    public int ConversionHealingPerGroup = 50;

    [DataField]
    public List<ProtoId<DamageTypePrototype>> PhysicalDamageTypes = new() { "Blunt", "Slash", "Piercing" };

    [DataField]
    public List<ProtoId<DamageTypePrototype>> ThermalDamageTypes = new() { "Heat", "Shock", "Cold", "Caustic" };

    [DataField]
    public TimeSpan ConversionBlindnessDuration = TimeSpan.FromSeconds(10);

    /// <summary>Урон шага извлечения души.</summary>
    [DataField]
    public DamageSpecifier SoulExtractionDamage = new() { DamageDict = { ["Blunt"] = 5, ["Heat"] = 5 } };

    /// <summary>Длительность паралича при обращении.</summary>
    [DataField]
    public TimeSpan ConversionParalyzeDuration = TimeSpan.FromSeconds(10);

    /// <summary>Длительность паралича при извлечении.</summary>
    [DataField]
    public TimeSpan SoulExtractionParalyzeDuration = TimeSpan.FromSeconds(20);

    /// <summary>Дальность участника ритуала.</summary>
    [DataField]
    public float RitualParticipantRange = 1.5f;

    /// <summary>
    /// Энергия за обращение живого гуманоида.
    /// </summary>
    [DataField]
    public int ConvertPower = 200;

    /// <summary>
    /// Энергия за извлечение души трупа или жертвы с имплантом защиты разума.
    /// </summary>
    [DataField]
    public int SoulExtractPower = 600;

    /// <summary>
    /// Длительность ритуала обращения в секундах.
    /// </summary>
    [DataField]
    public int ConvertThresholdSeconds = 9;

    /// <summary>
    /// Длительность ритуала извлечения души и сожжения тела в секундах.
    /// </summary>
    [DataField]
    public int SoulExtractThresholdSeconds = 17;

    /// <summary>
    /// Прототип вместилища души, создаваемого при извлечении.
    /// </summary>
    [DataField]
    public EntProtoId SoulVesselPrototype = "SunriseSoulVessel";

    /// <summary>Правила поглощения жертвы после завершения ритуала.</summary>
    [DataField]
    public SoulConsumptionSettings SoulConsumption = new();

    /// <summary>
    /// Звук успешного обращения.
    /// </summary>
    [DataField]
    public SoundSpecifier? ConvertSound = new SoundPathSpecifier("/Audio/_Sunrise/ClockworkCult/invoke_general.ogg");

    /// <summary>
    /// Звук извлечения души и сожжения тела.
    /// </summary>
    [DataField]
    public SoundSpecifier? SoulExtractSound = new SoundPathSpecifier("/Audio/_Sunrise/ClockworkCult/reconstruct.ogg");

    /// <summary>
    /// Серверный прогресс ритуала, принадлежащий конкретной пристёгнутой жертве.
    /// </summary>
    public int RitualSeconds;
    public EntityUid? RitualVictim;
    public bool ExtractingSoul;

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan NextSecond = TimeSpan.Zero;

    /// <summary>
    /// Интервал между шагами ритуала.
    /// </summary>
    [DataField]
    public TimeSpan TickInterval = TimeSpan.FromSeconds(1);

    /// <summary>
    /// Прототип Сердца Ратвара, призываемого на Алтаре.
    /// </summary>
    [DataField]
    public EntProtoId HeartPrototype = "SunriseHeartOfRatvar";

    /// <summary>
    /// Прототип указателя небесных деталей, выдаваемого при призыве Сердца.
    /// </summary>
    [DataField]
    public EntProtoId PinpointerPrototype = "SunriseClockworkPinpointer";

    /// <summary>
    /// Визуальный эффект реконструкции при призыве Сердца.
    /// </summary>
    [DataField]
    public EntProtoId ReconstructEffectPrototype = "SunriseEffectReconstruct";

    /// <summary>
    /// Звук призыва Сердца на Алтаре.
    /// </summary>
    [DataField]
    public SoundSpecifier? SummonHeartSound = new SoundPathSpecifier("/Audio/_Sunrise/ClockworkCult/reconstruct.ogg");
}

[Serializable, NetSerializable]
public enum ClockworkAltarLayers : byte
{
    Base,
}

[Serializable, NetSerializable]
public enum ClockworkAltarVisuals : byte
{
    State,
}

[Serializable, NetSerializable]
public enum ClockworkAltarVisualState : byte
{
    Off,
    Idle,
    Active,
}
