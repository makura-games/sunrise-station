using Content.Shared.Damage;

namespace Content.Server._Sunrise.Explosion.Components;

/// <summary>
/// Смещает взрыв приклеенного заряда от установившего его игрока в сторону цели.
/// </summary>
[RegisterComponent]
public sealed partial class ShapedExplosiveComponent : Component
{
    /// <summary>
    /// Мировое направление Robust (0 — юг) с шагом 90°; null означает взрыв без смещения.
    /// </summary>
    [ViewVariables]
    public Angle? Direction;

    /// <summary>
    /// Смещение эпицентра вперёд от заряда в метрах.
    /// </summary>
    [DataField]
    public float ExplosionOffset = 2f;

    /// <summary>
    /// Дополнительный прямой урон поверхности, к которой приклеен заряд.
    /// </summary>
    [DataField]
    public DamageSpecifier? DirectStructuralDamage;
}
