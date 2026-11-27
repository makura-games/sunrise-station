using Robust.Shared.GameStates;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared._Sunrise.ClockworkCult.Components;

/// <summary>
/// Component for the Ark of the Clockwork Justiciar gateway structure.
/// Maintains the countdown to Ratvar's arrival.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true), AutoGenerateComponentPause]
public sealed partial class ArkOfClockworkJusticarComponent : Component
{
    /// <summary>
    /// When the ritual finishes and Ratvar arrives.
    /// </summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoNetworkedField, AutoPausedField]
    public TimeSpan CountdownEnd;

    /// <summary>
    /// Total duration of the summoning ritual (default 180 seconds).
    /// </summary>
    [DataField, AutoNetworkedField]
    public TimeSpan CountdownDuration = TimeSpan.FromSeconds(180);

    /// <summary>
    /// Timestamp for next pulse effect during defense.
    /// </summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan NextPulse = TimeSpan.Zero;

    /// <summary>
    /// Interval between Ark pulses (5 seconds).
    /// </summary>
    [DataField]
    public TimeSpan PulseInterval = TimeSpan.FromSeconds(5);

    /// <summary>
    /// Radius of the Ark pulse waves (8 tiles).
    /// </summary>
    [DataField]
    public float PulseRange = 8f;

    /// <summary>
    /// Current stage of activation (1, 2, or 3).
    /// </summary>
    [DataField, AutoNetworkedField]
    public int ActivationStage;

    /// <summary>
    /// Whether the summoning was completed and Ratvar has risen.
    /// </summary>
    [DataField, AutoNetworkedField]
    public bool SummonComplete;

    /// <summary>
    /// Активный зацикленный аудиопоток текущей стадии Ковчега.
    /// </summary>
    public EntityUid? StageAudioStream;

    /// <summary>
    /// Активный аудиопоток пульса Ковчега (для исключения наложения звуков).
    /// </summary>
    public EntityUid? PulseAudioStream;
}
