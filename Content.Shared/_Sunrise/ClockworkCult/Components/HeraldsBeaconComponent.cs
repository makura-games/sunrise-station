using Content.Shared.Damage;
using Robust.Shared.Audio;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared._Sunrise.ClockworkCult.Components;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, AutoGenerateComponentPause]
public sealed partial class HeraldsBeaconComponent : Component
{
    /// <summary>
    /// Clockwork power generated every pulse interval.
    /// </summary>
    [DataField, AutoNetworkedField]
    public int PowerPerPulse = 10;

    /// <summary>
    /// Healing applied to friendly cultists in range every pulse interval.
    /// </summary>
    [DataField]
    public DamageSpecifier HealAmount = new();

    /// <summary>
    /// Range of the beacon healing aura.
    /// </summary>
    [DataField, AutoNetworkedField]
    public float Range = 5.0f;

    /// <summary>
    /// Next time the beacon pulses.
    /// </summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan NextPulse = TimeSpan.Zero;

    /// <summary>
    /// Pulse interval.
    /// </summary>
    [DataField]
    public TimeSpan PulseInterval = TimeSpan.FromSeconds(2);

    /// <summary>
    /// Chance to convert neighboring floor to brass.
    /// </summary>
    [DataField]
    public float TileConversionChance = 0.2f;

    /// <summary>
    /// Target tile definition ID for conversion.
    /// </summary>
    [DataField]
    public string TargetTileId = "FloorBrass";

    /// <summary>
    /// Range for winding up cogscarabs.
    /// </summary>
    [DataField]
    public float ScarabRange = 7.0f;

    /// <summary>
    /// Wind-up duration in seconds for cogscarabs.
    /// </summary>
    [DataField]
    public float ScarabWindUpSeconds = 150f;

    /// <summary>
    /// Sound played when the beacon pulses.
    /// </summary>
    [DataField]
    public SoundSpecifier? PulseSound = new SoundPathSpecifier("/Audio/_Sunrise/ClockworkCult/invoke_general.ogg");
}
