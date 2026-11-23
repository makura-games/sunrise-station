using Content.Shared._Sunrise.WorldConversion;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.FixedPoint;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared._Sunrise.ClockworkCult.Components;

/// <summary>
/// Tracks an expanding/contracting Ratvarian reconstruction wave visual and executes its delayed
/// world conversion, healing, and silicon conversion once expansion completes.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, AutoGenerateComponentPause]
public sealed partial class ClockworkReconstructEffectComponent : Component
{
    /// <summary>
    /// Initial and final sprite scale multiplier (matches DM 0.1x start/end transform).
    /// </summary>
    [DataField, AutoNetworkedField]
    public float MinScale = 0.1f;

    /// <summary>
    /// Peak sprite scale multiplier after expansion completes.
    /// </summary>
    [DataField, AutoNetworkedField]
    public float MaxScale = 3.0f;

    /// <summary>
    /// Duration of the expansion phase before triggering the wave effect.
    /// </summary>
    [DataField, AutoNetworkedField]
    public TimeSpan ExpandDuration = TimeSpan.FromSeconds(2);

    /// <summary>
    /// Duration of the contraction phase after the wave triggers.
    /// </summary>
    [DataField, AutoNetworkedField]
    public TimeSpan ContractDuration = TimeSpan.FromSeconds(2);

    /// <summary>
    /// Server timestamp when the wave spawned.
    /// </summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoNetworkedField, AutoPausedField]
    public TimeSpan SpawnTime = TimeSpan.Zero;

    /// <summary>
    /// Server timestamp when the reconstruction effect executes.
    /// </summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan TriggerTime = TimeSpan.Zero;

    /// <summary>
    /// Whether the wave effect has already executed (defaults to true for purely visual spawns).
    /// </summary>
    [DataField]
    public bool Triggered = true;

    /// <summary>
    /// Optional cultist who triggered the wave.
    /// </summary>
    [ViewVariables]
    public EntityUid? User;

    /// <summary>
    /// Conversion and healing radius of the wave.
    /// </summary>
    [DataField]
    public float Radius = 4f;

    /// <summary>
    /// World conversion mapping applied when the wave triggers.
    /// </summary>
    [DataField]
    public ProtoId<WorldConversionMapPrototype> ConversionMap = "ClockworkWorldConversion";

    /// <summary>
    /// Brute damage healed on living cultists in range.
    /// </summary>
    [DataField]
    public float BruteHeal = 40f;

    /// <summary>
    /// Burn damage healed on living cultists in range.
    /// </summary>
    [DataField]
    public float BurnHeal = 40f;

    /// <summary>
    /// Stimulant reagent injected into living cultists in range.
    /// </summary>
    [DataField]
    public ProtoId<ReagentPrototype> EpinephrineReagent = "Epinephrine";

    /// <summary>
    /// Amount of <see cref="EpinephrineReagent"/> injected into living cultists in range.
    /// </summary>
    [DataField]
    public FixedPoint2 EpinephrineAmount = FixedPoint2.New(5);
}
