namespace Content.Server._Sunrise.Soul;

/// <summary>
/// Уведомляет сосуд о завершении захвата души.
/// Target может ожидать удаления. При Searching исходный Mind не переносится в сосуд, который ожидает игрока гостроли.
/// </summary>
[ByRefEvent]
public readonly record struct SoulCapturedEvent(EntityUid User, EntityUid Target, EntityUid Mind, bool IsBrain, bool Searching);
