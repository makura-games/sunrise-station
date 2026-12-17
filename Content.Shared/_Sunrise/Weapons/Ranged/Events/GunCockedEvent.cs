namespace Content.Shared.Weapons.Ranged.Events;

/// <summary>
/// Вызывается на оружии при нажатии клавиши ручного передергивания затвора.
/// </summary>
[ByRefEvent]
public record struct GunCockedEvent(EntityUid User)
{
    /// <summary>
    /// Отменяет обычный цикл затвора, если вместо него запускается исправление клина.
    /// </summary>
    public bool Cancelled { get; set; }
}
