using Content.Shared.Tag;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared._Sunrise.ClockworkCult.Components;

/// <summary>
/// Clockwork golem construct capable of repairing itself with brass sheets and leaving remains on destruction.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class ClockworkGolemComponent : Component
{
    /// <summary>
    /// Duration in seconds of the brass self-repair DoAfter.
    /// </summary>
    [DataField, AutoNetworkedField]
    public float HealTime = 1f;

    /// <summary>
    /// Number of brass sheets consumed per repair.
    /// </summary>
    [DataField, AutoNetworkedField]
    public int HealBrassCost = 2;

    /// <summary>
    /// Total damage repaired per brass repair action.
    /// </summary>
    [DataField, AutoNetworkedField]
    public float HealAmount = 40f;

    /// <summary>
    /// Remains prototype spawned when the golem is destroyed.
    /// </summary>
    [DataField]
    public EntProtoId RemainsPrototype = "SunriseClockworkGolemRemains";

    /// <summary>
    /// Tag prototype identifying brass sheets used for self-repair.
    /// </summary>
    [DataField]
    public ProtoId<TagPrototype> BrassSheetTag = "SunriseClockworkBrassSheet";
}
