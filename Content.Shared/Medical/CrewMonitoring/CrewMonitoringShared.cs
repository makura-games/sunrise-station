using Content.Shared.Medical.SuitSensors;
using Robust.Shared.Serialization;
using Robust.Shared.Map; // Sunrise-add перейти к месту клика для ИИ

namespace Content.Shared.Medical.CrewMonitoring;

[Serializable, NetSerializable]
public enum CrewMonitoringUIKey
{
    Key
}

[Serializable, NetSerializable]
public sealed class CrewMonitoringState : BoundUserInterfaceState
{
    public List<SuitSensorStatus> Sensors;
    public bool CorpseAlertEnabled;

    public CrewMonitoringState(List<SuitSensorStatus> sensors, bool corpseAlertEnabled = false)
    {
        Sensors = sensors;
        CorpseAlertEnabled = corpseAlertEnabled;
    }
}

[Serializable, NetSerializable]
public sealed class CrewMonitoringToggleCorpseAlertMessage : BoundUserInterfaceMessage
{
}
// Sunrise-start перейти к месту клика для ИИ
[Serializable, NetSerializable]
public sealed partial class CrewMonitoringWarpRequestMessage : BoundUserInterfaceMessage
{
    public NetCoordinates Coordinates;

    public CrewMonitoringWarpRequestMessage(NetCoordinates coordinates)
    {
        Coordinates = coordinates;
    }
}
// Sunrise-end
