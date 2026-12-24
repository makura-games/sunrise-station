using Robust.Shared.Serialization;

namespace Content.Shared.Medical.CrewMonitoring;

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
