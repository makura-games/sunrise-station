namespace Content.Shared._Sunrise.Doors;

/// <summary>
/// Уведомление об отказе при фактической попытке открыть или закрыть дверь.
/// Проверки CanOpen/CanClose его не вызывают.
/// </summary>
[ByRefEvent]
public readonly record struct DoorOperationDeniedEvent(EntityUid User, bool IsBump = false);
