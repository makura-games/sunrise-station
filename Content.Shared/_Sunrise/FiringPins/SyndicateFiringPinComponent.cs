using Robust.Shared.GameStates;

namespace Content.Shared._Sunrise.FiringPins;

/// <summary>
/// Restricts firing to members of the Syndicate faction.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class SyndicateFiringPinComponent : Component
{
    [AutoNetworkedField]
    public bool CanUse;
}
