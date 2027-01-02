using Robust.Shared.GameStates;

namespace Content.Shared._Sunrise.Antags.Abductor;

/// <summary>
/// Связывает агента с действующей проекцией жилета.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class AbductorDisguisedComponent : Component
{
    [DataField, AutoNetworkedField]
    public EntityUid Projection;

    [DataField]
    public EntityUid Vest;

    [DataField]
    public EntityUid Snapshot;

    [DataField]
    public EntityUid SnapshotMap;

    [DataField]
    public bool SnapshotExpired;

}

/// <summary>
/// Ссылается на снимок внешности, используемый проекцией.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class AbductorProjectionComponent : Component
{
    [DataField, AutoNetworkedField]
    public EntityUid Source;

    [DataField, AutoNetworkedField]
    public EntityUid Wearer;
}

/// <summary>
/// Скрывает служебный снимок, пока он находится рядом с проекцией.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class AbductorProjectionSourceComponent : Component;
