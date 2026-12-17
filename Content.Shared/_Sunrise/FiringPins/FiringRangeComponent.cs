using Robust.Shared.GameStates;

namespace Content.Shared._Sunrise.FiringPins;

/// <summary>
/// Allows test range firing pins to operate nearby.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class FiringRangeComponent : Component
{
    [DataField]
    public float Radius = 5f;

    [DataField]
    public bool RequireAnchored;
}
