namespace Content.Shared.Medical.CrewMonitoring;

public sealed partial class CrewMonitoringState
{
    /// <summary>
    ///     Игнорировать ли неизвестные датчики при формировании тревоги о погибших.
    ///     Неизвестные датчики остаются видимыми в списке; отключается только вызываемая ими тревога.
    /// </summary>
    public bool IgnoreUnknownSensorsEnabled;
}
