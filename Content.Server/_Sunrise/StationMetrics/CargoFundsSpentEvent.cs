namespace Content.Server._Sunrise.StationMetrics;

/// <summary>
/// Broadcast-событие об успешной оплате заказа карго со счёта станции.
/// </summary>
/// <param name="Station">Станция, со счёта которой списаны средства.</param>
/// <param name="Cost">Стоимость заказа.</param>
[ByRefEvent]
public readonly record struct CargoFundsSpentEvent(EntityUid Station, int Cost);
