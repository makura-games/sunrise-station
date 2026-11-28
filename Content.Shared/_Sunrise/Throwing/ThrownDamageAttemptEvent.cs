namespace Content.Shared._Sunrise.Throwing;

/// <summary>
/// Проверяет только урон данного столкновения брошенного предмета, не затрагивая другие источники урона.
/// Вызывается на брошенном предмете перед применением DamageOtherOnHit.
/// </summary>
[ByRefEvent]
public record struct ThrownDamageAttemptEvent(EntityUid Target, EntityUid? Thrower)
{
    public bool Cancelled;
}
