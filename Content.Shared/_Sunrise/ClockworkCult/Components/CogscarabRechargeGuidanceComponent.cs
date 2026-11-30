using Robust.Shared.GameStates;
using Robust.Shared.Map;
using Robust.Shared.Serialization;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared._Sunrise.ClockworkCult.Components;

/// <summary>
/// Личный указатель скарабея к действующему маяку; серверная цель не обязана находиться в PVS владельца.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, AutoGenerateComponentPause]
public sealed partial class CogscarabRechargeGuidanceComponent : Component
{
    public override bool SendOnlyToOwner => true;

    [DataField, AutoNetworkedField]
    public MapCoordinates Target;

    [DataField, AutoNetworkedField]
    public CogscarabGuidanceState State;

    [DataField]
    public EntityUid? Beacon;

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan NextUpdate;
}

[Serializable, NetSerializable]
public enum CogscarabGuidanceState : byte
{
    Unavailable,
    OtherMap,
    Tracking,
    InsideZone,
}
