namespace Content.Server._Sunrise.StationMetrics;

/// <summary>
/// Рассылается (направленно на станцию и broadcast) после каждого планового расчёта метрик.
/// </summary>
/// <param name="Station">Основная станция раунда.</param>
/// <param name="Metrics">Снимок метрик. Если основных станций несколько, снимок у них общий.</param>
[ByRefEvent]
public readonly record struct StationMetricsUpdatedEvent(EntityUid Station, StationMetricsSnapshot Metrics);
