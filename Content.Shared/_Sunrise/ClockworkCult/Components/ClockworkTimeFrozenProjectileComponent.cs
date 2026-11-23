using System.Numerics;
using Robust.Shared.GameStates;
using Robust.Shared.Physics;

namespace Content.Shared._Sunrise.ClockworkCult.Components;

/// <summary>
/// Tracks a projectile or thrown item temporarily suspended mid-flight inside a temporal stasis dome.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class ClockworkTimeFrozenProjectileComponent : Component
{
    /// <summary>
    /// Saved linear velocity restored once the stasis dome expires.
    /// </summary>
    [ViewVariables]
    public Vector2 SavedLinearVelocity;

    /// <summary>
    /// Saved angular velocity restored once the stasis dome expires.
    /// </summary>
    [ViewVariables]
    public float SavedAngularVelocity;

    /// <summary>
    /// Original physics body type restored when unfreezing.
    /// </summary>
    [ViewVariables]
    public BodyType OriginalBodyType = BodyType.Dynamic;

    /// <summary>
    /// Velocity multiplier applied while inside the stasis dome.
    /// </summary>
    [ViewVariables]
    public float SpeedMultiplier = 0.08f;

    /// <summary>
    /// Stasis dome entity currently slowing this projectile or thrown item.
    /// </summary>
    [ViewVariables]
    public EntityUid DomeUid;
}
