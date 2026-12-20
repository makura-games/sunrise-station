using System.Numerics;
using Content.Shared.Damage;
using Robust.Shared.Map;

namespace Content.Shared.Weapons.Hitscan.Events;

/// <summary>
/// Raised on the hitscan entity when "fired". This could be from reflections or from the gun. This is the catalyst that
/// other systems will listen for to actually shoot the gun.
/// </summary>
[ByRefEvent]
public record struct HitscanTraceEvent
{
    /// <summary>
    /// Location the hitscan was fired from.
    /// </summary>
    public EntityCoordinates FromCoordinates;

    /// <summary>
    /// Direction that the ray was fired towards.
    /// </summary>
    public Vector2 ShotDirection;

    /// <summary>
    /// Gun that was fired - this will always be the original weapon even if reflected.
    /// </summary>
    public EntityUid Gun;

    /// <summary>
    /// Player who shot the gun, if null the gun was fired by itself.
    /// </summary>
    public EntityUid? Shooter;

    /// <summary>
    /// Target that was being aimed at (Not necessarily hit).
    /// </summary>
    public EntityUid? Target;

    // Sunrise edit start - Starlight hitscan integration
    /// <summary>
    /// The effect list being used
    /// </summary>
    public List<HitscanTrace>? OutputTrace;
    // Sunrise edit end

    // Sunrise added start - проверка отрезка летящего импульса
    public float? SegmentDistance;
    public bool SegmentHit;

    /// <summary>Остаток дальности перехваченного выстрела перед трассировкой.</summary>
    public float? DistanceLimit;
    // Sunrise added end
}

/// <summary>
/// All data known data for when a hitscan is actually fired.
/// </summary>
public record struct HitscanRaycastFiredData
{
    /// <summary>
    /// Direction that the ray was fired towards.
    /// </summary>
    public Vector2 ShotDirection;

    // Sunrise added start - переносим остаток дальности перехваченного луча в отражение
    /// <summary>Остаток дальности перехваченного выстрела после столкновения.</summary>
    public float? RemainingRange;
    // Sunrise added end

    /// <summary>
    /// The entity that got hit, if null the raycast didn't hit anyone.
    /// </summary>
    public EntityUid? HitEntity;

    /// <summary>
    /// Gun that fired the raycast.
    /// </summary>
    public EntityUid Gun;

    /// <summary>
    /// The hitscan entity
    /// </summary>
    public EntityUid Hitscan;

    /// <summary>
    /// Player who shot the gun, if null the gun was fired by itself.
    /// </summary>
    public EntityUid? Shooter;

    // Sunrise edit start - Starlight hitscan integration
    /// <summary>
    /// The location of the impact, if null the raycast didn't hit anyone.
    /// </summary>
    public Vector2? HitPosition;

    /// <summary>
    /// A list of all hitscans in the trace, used for final rendering.
    /// </summary>
    public List<HitscanTrace> OutputTrace;
    // Sunrise edit end
}

/// <summary>
/// Try to hit the targeted entity with a hitscan laser. Stuff like the reflection system should listen for this and
/// cancel the event if the laser was reflected.
/// </summary>
[ByRefEvent]
public struct AttemptHitscanRaycastFiredEvent
{
    /// <summary>
    /// Data for the hitscan that was fired.
    /// </summary>
    public HitscanRaycastFiredData Data;

    /// <summary>
    /// Set to true the hitscan is cancelled (e.g. due to reflection).
    /// Cancelled hitscans should not apply damage or trigger follow-up effects.
    /// </summary>
    public bool Cancelled;
}

/// <summary>
/// Raised on the targeted entity of the hitscan to allow it to respond to being struck.
/// </summary>
[ByRefEvent]
public struct HitscanRaycastStrikeEvent
{
    /// <summary>
    /// Data for the hitscan that was fired.
    /// </summary>
    public HitscanRaycastFiredData Data;
}


/// <summary>
/// Results of a hitscan raycast and will be raised on the raycast entity on itself. Stuff like the damage system should
/// listen for this. At this point we KNOW the laser hit the entity.
/// </summary>
[ByRefEvent]
public struct HitscanRaycastFiredEvent
{
    /// <summary>
    /// Data for the hitscan that was fired.
    /// </summary>
    public HitscanRaycastFiredData Data;
}

[ByRefEvent]
public record struct HitscanDamageDealtEvent
{
    /// <summary>
    /// Target that was dealt damage.
    /// </summary>
    public EntityUid Target;

    /// <summary>
    /// The amount of damage that the target was dealt.
    /// </summary>
    public DamageSpecifier DamageDealt;
}

// Sunrise added start - перехват hitscan-лучей куполом остановки времени
/// <summary>
/// Вызывается до применения эффектов и урона hitscan, позволяя системам, например
/// куполам временного стазиса, отменить или укоротить луч.
/// </summary>
[ByRefEvent]
public struct BeforeHitscanRaycastEvent
{
    public EntityCoordinates FromCoordinates;
    public Vector2 ShotDirection;
    public EntityUid Gun;
    public EntityUid? Shooter;
    public EntityUid? Target;
    public EntityUid Hitscan;
    public float MaxDistance;
    public float HitDistance;
    public bool Cancel;
    public float? TruncateDistance;
}
// Sunrise added end
