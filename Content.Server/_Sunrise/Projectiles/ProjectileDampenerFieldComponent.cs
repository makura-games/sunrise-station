namespace Content.Server._Sunrise.Projectiles;

/// <summary>
/// Поле, внутри которого снаряды летят медленнее и бьют слабее. Границу поля задаёт фикстура сущности.
/// </summary>
[RegisterComponent]
[Access(typeof(ProjectileDampenerFieldSystem))]
public sealed partial class ProjectileDampenerFieldComponent : Component
{
    /// <summary>
    /// Множитель скорости снаряда внутри поля.
    /// </summary>
    [DataField]
    public float SpeedModifier = 0.4f;

    /// <summary>
    /// Множитель урона снаряда внутри поля.
    /// </summary>
    [DataField]
    public float DamageModifier = 0.75f;
}
