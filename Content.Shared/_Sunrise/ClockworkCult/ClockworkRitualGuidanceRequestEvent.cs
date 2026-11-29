namespace Content.Shared._Sunrise.ClockworkCult;

/// <summary>
/// Передаёт серверу применение подготовленных чар наведения без зависимости shared-кода от игрового правила.
/// </summary>
[ByRefEvent]
public readonly record struct ClockworkRitualGuidanceRequestEvent(EntityUid User);

/// <summary>
/// Передаёт серверу выбор из уже проверяемого интерфейса плиты без повторной подписки на её BUI-сообщение.
/// </summary>
[ByRefEvent]
public readonly record struct ClockworkRitualGuidanceSelectionEvent(EntityUid User, string Token);
