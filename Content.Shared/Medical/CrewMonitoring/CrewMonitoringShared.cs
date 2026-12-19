using Content.Shared.Medical.SuitSensors;
using Robust.Shared.Serialization;

namespace Content.Shared.Medical.CrewMonitoring;

[Serializable, NetSerializable]
public enum CrewMonitoringUIKey
{
    Key
}

[Serializable, NetSerializable]
public sealed partial class CrewMonitoringState : BoundUserInterfaceState // Sunrise edit - partial для Sunrise-расширений состояния мониторинга.
{
    public List<SuitSensorStatus> Sensors;
    public bool CorpseAlertEnabled;

    public CrewMonitoringState(List<SuitSensorStatus> sensors, bool corpseAlertEnabled = false, bool ignoreUnknownSensorsEnabled = false) // Sunrise edit - дополнительный флаг игнорирования неизвестных датчиков.
    {
        Sensors = sensors;
        CorpseAlertEnabled = corpseAlertEnabled;
        IgnoreUnknownSensorsEnabled = ignoreUnknownSensorsEnabled; // Sunrise added - синхронизация состояния игнорирования неизвестных датчиков.
    }
}

[Serializable, NetSerializable]
public sealed class CrewMonitoringToggleCorpseAlertMessage : BoundUserInterfaceMessage
{
}
