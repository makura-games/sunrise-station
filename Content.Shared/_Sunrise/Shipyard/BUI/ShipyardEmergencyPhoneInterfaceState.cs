using Robust.Shared.Serialization;

namespace Content.Shared._Sunrise.Shipyard.BUI;

[Serializable, NetSerializable]
public enum ShipyardEmergencyPhoneUiKey : byte
{
    Key,
}

[Serializable, NetSerializable]
public sealed class ShipyardEmergencyPhoneInterfaceState(List<ShipyardEmergencyShuttle> shuttles) : BoundUserInterfaceState
{
    public readonly List<ShipyardEmergencyShuttle> Shuttles = shuttles;
}

[Serializable, NetSerializable]
public readonly record struct ShipyardEmergencyShuttle(NetEntity Console, NetEntity Shuttle, string Name, int Refund, string Currency);

[Serializable, NetSerializable]
public sealed class ShipyardEmergencySellMessage(NetEntity console, NetEntity shuttle) : BoundUserInterfaceMessage
{
    public readonly NetEntity Console = console;
    public readonly NetEntity Shuttle = shuttle;
}
