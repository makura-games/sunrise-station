namespace Content.Server._Sunrise.Soul;

/// <summary>
/// Вызывается на сосуде сразу после выселения разума, чтобы подписчики сняли связанные с сосудом роли.
/// Сам сосуд ещё существует, но разума в нём уже нет.
/// </summary>
/// <remarks>
/// User равен null, если сосуд освободился без участия игрока, например по истечении отсрочки отключившегося.
/// При создании тела через <see cref="SoulConstructSystem"/> событие не вызывается: разум остаётся на службе.
/// </remarks>
[ByRefEvent]
public readonly record struct SoulVesselEmptyingEvent(EntityUid? User, EntityUid ReleasedMind);
