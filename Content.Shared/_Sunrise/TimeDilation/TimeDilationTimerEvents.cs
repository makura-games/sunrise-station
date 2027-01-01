namespace Content.Shared._Sunrise.TimeDilation;

/// <summary>Тик замедленных таймеров. Получатель события задаёт владельца часов.</summary>
[ByRefEvent]
public readonly record struct TimeDilationTimerTickEvent(float Speed);

/// <summary>Серверное изменение действующей скорости таймеров сущности.</summary>
[ByRefEvent]
public readonly record struct TimeDilationTimerSpeedChangedEvent;
