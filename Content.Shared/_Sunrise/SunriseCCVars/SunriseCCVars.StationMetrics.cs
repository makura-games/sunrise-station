using Robust.Shared.Configuration;

namespace Content.Shared._Sunrise.SunriseCCVars;

public sealed partial class SunriseCCVars
{
    /// <summary>
    /// Интервал расчёта метрик станции в секундах. Ноль использует <see cref="StorytellerCheckInterval"/>.
    /// </summary>
    public static readonly CVarDef<float> StationMetricsUpdateInterval =
        CVarDef.Create("station_metrics.update_interval", 0f, CVar.SERVERONLY | CVar.ARCHIVE);

    /// <summary>
    /// Коэффициент EMA для оценки вооружённого экипажа и мехов (0..1), меньшее значение сглаживает сильнее.
    /// </summary>
    public static readonly CVarDef<float> StationMetricsEmaAlpha =
        CVarDef.Create("station_metrics.ema_alpha", 0.25f, CVar.SERVERONLY | CVar.ARCHIVE);

    /// <summary>
    /// Максимальная доля, на которую оценка материалов может упасть за один расчёт (0..1).
    /// </summary>
    public static readonly CVarDef<float> StationMetricsMaterialDecay =
        CVarDef.Create("station_metrics.material_decay", 0.05f, CVar.SERVERONLY | CVar.ARCHIVE);

    /// <summary>
    /// Пишет ли система метрик станции структурированный лог для Loki.
    /// </summary>
    public static readonly CVarDef<bool> StationMetricsTelemetryEnabled =
        CVarDef.Create("station_metrics.telemetry_enabled", true, CVar.SERVERONLY | CVar.ARCHIVE);
}
