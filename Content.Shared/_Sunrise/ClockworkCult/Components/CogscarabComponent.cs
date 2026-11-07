using Robust.Shared.GameStates;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared._Sunrise.ClockworkCult.Components;

/// <summary>
/// Autonomous cogscarab construct supporting cult logistics, repairs, and harvesting.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, AutoGenerateComponentPause]
public sealed partial class CogscarabComponent : Component
{
    [DataField, AutoNetworkedField]
    public float WindUpSeconds = 150f;

    [DataField, AutoNetworkedField]
    public TimeSpan WindUpRemaining = TimeSpan.FromSeconds(150);

    [DataField]
    public float MaxWindUpSeconds = 150f;

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan NextTick;

    /// <summary>
    /// Whether the warning at 60 seconds of remaining windup has been triggered.
    /// </summary>
    [DataField]
    public bool Warned60;

    /// <summary>
    /// Whether the warning at 30 seconds of remaining windup has been triggered.
    /// </summary>
    [DataField]
    public bool Warned30;
}
