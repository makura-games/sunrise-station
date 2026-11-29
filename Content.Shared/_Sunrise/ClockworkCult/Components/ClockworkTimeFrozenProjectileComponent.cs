using System.Numerics;
using Robust.Shared.Physics;

namespace Content.Shared._Sunrise.ClockworkCult.Components;

/// <summary>
/// Хранит состояние снаряда или брошенного предмета, временно остановленного в куполе стазиса.
/// </summary>
[RegisterComponent]
public sealed partial class ClockworkTimeFrozenProjectileComponent : Component
{
    /// <summary>
    /// Сохранённая линейная скорость для восстановления после купола.
    /// </summary>
    [ViewVariables]
    public Vector2 SavedLinearVelocity;

    /// <summary>
    /// Сохранённая угловая скорость для восстановления после купола.
    /// </summary>
    [ViewVariables]
    public float SavedAngularVelocity;

    /// <summary>
    /// Исходный тип физического тела для восстановления после разморозки.
    /// </summary>
    [ViewVariables]
    public BodyType OriginalBodyType = BodyType.Dynamic;

    /// <summary>
    /// Множитель скорости внутри купола стазиса.
    /// </summary>
    [ViewVariables]
    public float SpeedMultiplier = 0.08f;

    /// <summary>
    /// Купол стазиса, замедляющий снаряд или брошенный предмет.
    /// </summary>
    [ViewVariables]
    public EntityUid DomeUid;
}
