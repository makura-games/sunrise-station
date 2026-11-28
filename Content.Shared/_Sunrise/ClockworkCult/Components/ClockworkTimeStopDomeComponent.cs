using System.Numerics;
using Robust.Shared.GameStates;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared._Sunrise.ClockworkCult.Components;

/// <summary>
/// Periodically applies a temporal stasis field around a clockwork time stop dome on the server,
/// suspending non-cultist movement, physical projectiles, thrown items, and hitscan rays.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentPause]
public sealed partial class ClockworkTimeStopDomeComponent : Component
{
    /// <summary>
    /// Radius around the dome (5x5 area -> 2.5 tiles) within which entities and projectiles are frozen.
    /// </summary>
    [DataField]
    public float Radius = 2.5f;

    /// <summary>
    /// Speed multiplier applied to affected entities inside the stasis dome.
    /// </summary>
    [DataField]
    public float SpeedMultiplier = 0.15f;

    /// <summary>
    /// Melee attack rate multiplier applied to affected entities inside the stasis dome.
    /// </summary>
    [DataField]
    public float AttackRateMultiplier = 0.33f;

    /// <summary>
    /// Velocity multiplier applied to projectiles and thrown items inside the stasis dome.
    /// </summary>
    [DataField]
    public float ProjectileSpeedMultiplier = 0.08f;

    /// <summary>
    /// Next simulation timestamp when the dome scans for targets.
    /// </summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan NextUpdate = TimeSpan.Zero;

    /// <summary>
    /// Interval between stasis field scans.
    /// </summary>
    [DataField]
    public TimeSpan UpdateInterval = TimeSpan.FromSeconds(0.05);

    /// <summary>
    /// How long the freeze remains active after the last dome pulse.
    /// </summary>
    [DataField]
    public TimeSpan SlowRefreshDuration = TimeSpan.FromSeconds(0.25);

    /// <summary>
    /// Server-side list of intercepted hitscan shots released when this dome expires.
    /// </summary>
    [ViewVariables]
    public List<FrozenHitscanShot> FrozenHitscans = new();

    /// <summary>
    /// Server-side list of frozen indicator visuals cleaned up when this dome expires.
    /// </summary>
    [ViewVariables]
    public List<EntityUid> FrozenVisuals = new();
}

/// <summary>
/// Captured hitscan beam data suspended at a stasis dome boundary or interior until the dome ends.
/// </summary>
public readonly record struct FrozenHitscanShot(
    EntProtoId HitscanProtoId,
    EntityCoordinates FromCoordinates,
    Vector2 ShotDirection,
    EntityUid Gun,
    EntityUid? Shooter,
    EntityUid? Target,
    float RemainingDistance);
