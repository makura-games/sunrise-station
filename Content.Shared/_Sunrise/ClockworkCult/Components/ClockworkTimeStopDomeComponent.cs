using System.Numerics;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared._Sunrise.ClockworkCult.Components;

/// <summary>
/// Периодически создаёт поле временного стазиса вокруг купола на сервере,
/// останавливая движение неправедников, снаряды, брошенные предметы и лучи hitscan.
/// </summary>
[RegisterComponent, AutoGenerateComponentPause]
public sealed partial class ClockworkTimeStopDomeComponent : Component
{
    /// <summary>Эффект остановленного луча.</summary>
    [DataField]
    public EntProtoId FrozenHitscanVisualPrototype = "EffectSparks";

    /// <summary>
    /// Радиус заморозки сущностей и снарядов вокруг купола (область 5x5, радиус 2.5 тайла).
    /// </summary>
    [DataField]
    public float Radius = 2.5f;

    /// <summary>
    /// Множитель скорости затронутых сущностей внутри купола.
    /// </summary>
    [DataField]
    public float SpeedMultiplier = 0.15f;

    /// <summary>
    /// Множитель частоты ближних атак затронутых сущностей внутри купола.
    /// </summary>
    [DataField]
    public float AttackRateMultiplier = 0.33f;

    /// <summary>
    /// Множитель скорости снарядов и брошенных предметов внутри купола.
    /// </summary>
    [DataField]
    public float ProjectileSpeedMultiplier = 0.08f;

    /// <summary>
    /// Время следующего поиска целей куполом.
    /// </summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan NextUpdate = TimeSpan.Zero;

    /// <summary>
    /// Интервал поиска целей поля стазиса.
    /// </summary>
    [DataField]
    public TimeSpan UpdateInterval = TimeSpan.FromSeconds(0.05);

    /// <summary>
    /// Длительность заморозки после последнего импульса купола.
    /// </summary>
    [DataField]
    public TimeSpan SlowRefreshDuration = TimeSpan.FromSeconds(0.25);

    /// <summary>
    /// Серверный список перехваченных hitscan, возобновляемых после исчезновения купола.
    /// </summary>
    [ViewVariables]
    public List<FrozenHitscanShot> FrozenHitscans = new();

    /// <summary>
    /// Серверный список замороженных индикаторов, удаляемых после исчезновения купола.
    /// </summary>
    [ViewVariables]
    public List<EntityUid> FrozenVisuals = new();
}

/// <summary>
/// Данные перехваченного hitscan, остановленного на границе или внутри купола до его исчезновения.
/// </summary>
public readonly record struct FrozenHitscanShot(
    EntProtoId HitscanProtoId,
    EntityCoordinates FromCoordinates,
    Vector2 ShotDirection,
    EntityUid Gun,
    EntityUid? Shooter,
    EntityUid? Target,
    float RemainingDistance);
