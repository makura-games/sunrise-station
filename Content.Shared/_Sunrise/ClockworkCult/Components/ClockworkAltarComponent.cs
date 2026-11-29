using Robust.Shared.Audio;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared._Sunrise.ClockworkCult.Components;

[RegisterComponent, AutoGenerateComponentPause]
public sealed partial class ClockworkAltarComponent : Component
{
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

    /// <summary>
    /// Прототип пепла, создаваемого при сожжении.
    /// </summary>
    [DataField]
    public EntProtoId AshPrototype = "Ash";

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
    /// Количество указателей, спавнящихся при призыве Сердца.
    /// </summary>
    [DataField]
    public int PinpointerSpawnCount = 3;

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
