using Robust.Shared.GameStates;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared._Sunrise.ClockworkCult.Components;

/// <summary>
/// Applied to entities within a temporal stasis field, freezing their movement completely.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, AutoGenerateComponentPause]
public sealed partial class ClockworkTimeSlowedComponent : Component
{
    /// <summary>
    /// Timestamp when the stasis freeze expires if not refreshed by a dome pulse.
    /// </summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField, AutoNetworkedField]
    public TimeSpan ExpiresAt = TimeSpan.Zero;

    /// <summary>
    /// Walk and sprint speed multiplier applied while the stasis effect is active.
    /// </summary>
    [DataField, AutoNetworkedField]
    public float SpeedModifier = 0.15f;

    /// <summary>
    /// Melee attack rate multiplier applied while the stasis effect is active.
    /// </summary>
    [DataField, AutoNetworkedField]
    public float AttackRateModifier = 0.33f;

    /// <summary>
    /// Tracks whether the client has already refreshed movement state locally upon expiration.
    /// </summary>
    [ViewVariables]
    public bool ClientExpired;
}
