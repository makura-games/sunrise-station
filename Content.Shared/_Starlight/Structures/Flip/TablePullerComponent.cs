using Robust.Shared.GameStates;
using Robust.Shared.Map;
using Content.Shared.DoAfter;

namespace Content.Shared._Starlight.Structures.Flip;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class TablePullerComponent : Component
{
    [DataField, AutoNetworkedField]
    public EntityUid Table;

    [DataField, AutoNetworkedField]
    public EntityCoordinates StartPosition;

    /// <summary>Общий для клиента и сервера сид попытки переворота.</summary>
    [DataField, AutoNetworkedField]
    public int AttemptSeed;

    [ViewVariables]
    public DoAfterId? FlipDoAfter;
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
