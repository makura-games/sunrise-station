using Robust.Shared.Audio;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared._Sunrise.ClockworkCult.Components;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, AutoGenerateComponentPause]
public sealed partial class ClockworkAltarComponent : Component
{
    /// <summary>
    /// Power granted upon converting a living humanoid.
    /// </summary>
    [DataField, AutoNetworkedField]
    public int ConvertPower = 200;

    /// <summary>
    /// Power granted upon extracting the soul of a corpse or mindshielded victim.
    /// </summary>
    [DataField, AutoNetworkedField]
    public int SoulExtractPower = 600;

    /// <summary>
    /// Ritual seconds required to complete conversion.
    /// </summary>
    [DataField, AutoNetworkedField]
    public int ConvertThresholdSeconds = 9;

    /// <summary>
    /// Ritual seconds required to extract soul and incinerate body.
    /// </summary>
    [DataField, AutoNetworkedField]
    public int SoulExtractThresholdSeconds = 17;

    /// <summary>
    /// Soul vessel prototype to spawn upon extraction.
    /// </summary>
    [DataField]
    public EntProtoId SoulVesselPrototype = "SunriseSoulVessel";

    /// <summary>
    /// Ash prototype to spawn upon incineration.
    /// </summary>
    [DataField]
    public EntProtoId AshPrototype = "Ash";

    /// <summary>
    /// Sound played when a conversion is successfully completed.
    /// </summary>
    [DataField]
    public SoundSpecifier? ConvertSound = new SoundPathSpecifier("/Audio/_Sunrise/ClockworkCult/invoke_general.ogg");

    /// <summary>
    /// Sound played when a soul is extracted and body is incinerated.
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
    /// Interval between ritual progress ticks.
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
