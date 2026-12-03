using Robust.Shared.Audio;
using Robust.Shared.Serialization;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared._Sunrise.ClockworkCult.Components;

[RegisterComponent, AutoGenerateComponentPause]
public sealed partial class HeraldsBeaconComponent : Component
{
    /// <summary>
    /// Количество энергии культа, генерируемое за каждый импульс маяка.
    /// </summary>
    [DataField]
    public int PowerPerPulse = 5;

    /// <summary>
    /// Время следующего импульса генерации энергии.
    /// </summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan NextPulse = TimeSpan.Zero;

    /// <summary>
    /// Интервал между импульсами генерации энергии.
    /// </summary>
    [DataField]
    public TimeSpan PulseInterval = TimeSpan.FromSeconds(2);

    /// <summary>
    /// Время следующего импульса лечения и очищения.
    /// </summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan NextHealPulse = TimeSpan.Zero;

    /// <summary>
    /// Интервал между импульсами лечения и очищения.
    /// </summary>
    [DataField]
    public TimeSpan HealInterval = TimeSpan.FromSeconds(6);

    /// <summary>
    /// Необязательный звук импульса маяка (по умолчанию отсутствует).
    /// </summary>
    [DataField]
    public SoundSpecifier? PulseSound;
}

[Serializable, NetSerializable]
public enum HeraldsBeaconLayers : byte
{
    Base,
}

[Serializable, NetSerializable]
public enum HeraldsBeaconVisuals : byte
{
    State,
}

[Serializable, NetSerializable]
public enum HeraldsBeaconVisualState : byte
{
    Off,
    On,
}
