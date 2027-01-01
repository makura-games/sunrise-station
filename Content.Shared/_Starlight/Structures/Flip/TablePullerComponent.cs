using Robust.Shared.GameStates;
using Robust.Shared.Map;

namespace Content.Shared._Starlight.Structures.Flip;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class TablePullerComponent : Component
{
    [DataField, AutoNetworkedField]
    public EntityUid Table;

    [DataField, AutoNetworkedField]
    public EntityCoordinates StartPosition;
}

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class TablePullTargetComponent : Component
{
    [DataField, AutoNetworkedField]
    public EntityUid Puller;
}

[ByRefEvent]
public record struct TablePullAttemptEvent(EntityUid User)
{
    public bool Handled;
}
