using Content.Shared._Sunrise.WorldConversion;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared._Sunrise.ClockworkCult.Components;

/// <summary>
/// Component placed on the central relic of the cult: The Heart of Ratvar.
/// Tracks broken seals, pulsing effects, and ritual summoning progress.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true), AutoGenerateComponentPause]
public sealed partial class HeartOfRatvarComponent : Component
{
    /// <summary>
    /// Whether the dial curse seal is currently active.
    /// </summary>
    [DataField, AutoNetworkedField]
    public bool CurseDial = true;

    /// <summary>
    /// Whether the upper mechanism curse seal is currently active.
    /// </summary>
    [DataField, AutoNetworkedField]
    public bool CurseUpper = true;

    /// <summary>
    /// Whether the lower mechanism curse seal is currently active.
    /// </summary>
    [DataField, AutoNetworkedField]
    public bool CurseLower = true;

    /// <summary>
    /// Total count of remaining curse seals on the heart.
    /// </summary>
    public int TotalCurses => (CurseDial ? 1 : 0) + (CurseUpper ? 1 : 0) + (CurseLower ? 1 : 0);

    /// <summary>
    /// Whether the Heart is actively channeling the summoning ritual.
    /// </summary>
    [DataField, AutoNetworkedField]
    public bool Summoning;

    /// <summary>
    /// Current stage of summoning (1 to 3).
    /// </summary>
    [DataField, AutoNetworkedField]
    public int SummonStage;

    /// <summary>
    /// Timestamp for next pulse effect.
    /// </summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan NextPulse = TimeSpan.Zero;

    /// <summary>
    /// Interval between heart pulses (5 seconds).
    /// </summary>
    [DataField]
    public TimeSpan PulseInterval = TimeSpan.FromSeconds(5);

    /// <summary>
    /// Effective radius of the pulse wave, growing from 3 up to 12.
    /// </summary>
    [DataField, AutoNetworkedField]
    public float CaptureRange = 3f;

    /// <summary>
    /// Total pulses emitted so far (increases range by +1 every 3 pulses).
    /// </summary>
    [DataField, AutoNetworkedField]
    public int PulseCount;

    /// <summary>
    /// Conversion map applied during heart pulses.
    /// </summary>
    [DataField, AutoNetworkedField]
    public ProtoId<WorldConversionMapPrototype> ConversionMap = "ClockworkWorldConversion";
}
