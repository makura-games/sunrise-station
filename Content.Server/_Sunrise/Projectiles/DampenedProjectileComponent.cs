namespace Content.Server._Sunrise.Projectiles;

/// <summary>
/// Есть у снаряда, пока он летит внутри <see cref="ProjectileDampenerFieldComponent"/>.
/// </summary>
[RegisterComponent]
[Access(typeof(ProjectileDampenerFieldSystem))]
public sealed partial class DampenedProjectileComponent : Component
{
    /// <summary>
    /// Поле, которое замедлило снаряд. Вложенные поля эффект не усиливают.
    /// </summary>
    [ViewVariables]
    public EntityUid Field;

    /// <summary>
    /// Множитель скорости, который вернётся обратно на выходе из поля.
    /// </summary>
    [ViewVariables]
    public float SpeedModifier;

    /// <summary>
    /// Множитель урона, который вернётся обратно на выходе из поля.
    /// </summary>
    [ViewVariables]
    public float DamageModifier;
}
