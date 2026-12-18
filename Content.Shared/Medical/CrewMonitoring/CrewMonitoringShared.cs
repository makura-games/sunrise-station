using Content.Shared.Medical.SuitSensors;
using Robust.Shared.Serialization;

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

    /// <summary>
    ///     Игнорировать ли неизвестные датчики при формировании тревоги о погибших.
    ///     Неизвестные датчики остаются видимыми в списке; отключается только вызовемая ими тревога.
    /// </summary>
    public bool IgnoreUnknownSensorsEnabled;

    public CrewMonitoringState(List<SuitSensorStatus> sensors, bool corpseAlertEnabled = false, bool ignoreUnknownSensorsEnabled = false)
    {
        Sensors = sensors;
        CorpseAlertEnabled = corpseAlertEnabled;
        IgnoreUnknownSensorsEnabled = ignoreUnknownSensorsEnabled;
    }
}

[Serializable, NetSerializable]
public sealed class CrewMonitoringToggleCorpseAlertMessage : BoundUserInterfaceMessage
{
}

/// <summary>
///     Переключение игнорирования неизвестных датчиков при формировании тревоги о погибших.
///     Передаётся явно выбранное состояние, а не инверсия.
/// </summary>
[Serializable, NetSerializable]
public sealed class CrewMonitoringToggleIgnoreUnknownSensorsMessage(bool ignored) : BoundUserInterfaceMessage
{
    /// <summary>
    ///     Запрошенное состояние настройки: true - игнорировать неизвестные датчики при проверке тревоги, false - обрабатывать как обычно.
    /// </summary>
    public bool Ignored { get; } = ignored;
}
