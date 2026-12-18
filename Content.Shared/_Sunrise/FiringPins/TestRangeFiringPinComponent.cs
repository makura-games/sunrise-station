using Robust.Shared.GameStates;

namespace Content.Shared._Sunrise.FiringPins;

/// <summary>
/// Limits firing to a firing range until emagged.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class TestRangeFiringPinComponent : Component
{
    [DataField, AutoNetworkedField]
    public bool Emagged;
}
