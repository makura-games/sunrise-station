namespace Content.Shared._Sunrise.Throwing;

/// <summary>
/// Проверяет только урон данного столкновения брошенного предмета, не затрагивая другие источники урона.
/// Вызывается один раз на брошенном предмете перед ThrowDoHitEvent; решение передаётся всем источникам урона.
/// </summary>
[ByRefEvent]
public record struct ThrownDamageAttemptEvent(EntityUid Target, EntityUid? Thrower)
{
    public bool Cancelled;
}
