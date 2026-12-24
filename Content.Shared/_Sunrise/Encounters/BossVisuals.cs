using Robust.Shared.Serialization;

namespace Content.Shared._Sunrise.Encounters;

/// <summary>
/// Ключи внешнего вида босса.
/// </summary>
[Serializable, NetSerializable]
public enum BossVisuals : byte
{
    /// <summary>
    /// Текущее <see cref="BossVisualState"/>.
    /// </summary>
    State,
}

/// <summary>
/// Что показывает спрайт босса.
/// </summary>
[Serializable, NetSerializable]
public enum BossVisualState : byte
{
    /// <summary>
    /// Обычный вид.
    /// </summary>
    Normal,

    /// <summary>
    /// Просыпается, бой вот-вот начнётся.
    /// </summary>
    Waking,

    /// <summary>
    /// Замахивается перед серией атак.
    /// </summary>
    Charging,

    /// <summary>
    /// Отрывается от земли, его ещё можно ударить.
    /// </summary>
    Lifting,

    /// <summary>
    /// Вне досягаемости: в воздухе или посреди телепортации.
    /// </summary>
    Phased,
}
