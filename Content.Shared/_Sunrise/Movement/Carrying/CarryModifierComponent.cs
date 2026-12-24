using Robust.Shared.GameStates;

namespace Content.Shared._Sunrise.Movement.Carrying;

/// <summary>
/// Помогает носильщику быстрее поднимать других и меньше замедляться под их весом.
/// </summary>
[RegisterComponent, NetworkedComponent]
[Access(typeof(SharedCarryingSystem))]
public sealed partial class CarryModifierComponent : Component
{
    /// <summary>
    /// Множитель времени, за которое носильщик поднимает цель.
    /// </summary>
    [DataField]
    public float PickupTimeModifier = 0.5f;

    /// <summary>
    /// Какую долю замедления от ноши снимает компонент: 0 — ничего, 1 — всё.
    /// </summary>
    [DataField]
    public float SlowdownReduction = 0.5f;
}
