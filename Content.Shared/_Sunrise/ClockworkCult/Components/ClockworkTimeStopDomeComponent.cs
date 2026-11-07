using Robust.Shared.GameStates;

namespace Content.Shared._Sunrise.ClockworkCult.Components;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class ClockworkTimeStopDomeComponent : Component
{
    [DataField, AutoNetworkedField]
    public float Radius = 4.0f;

    [DataField, AutoNetworkedField]
    public TimeSpan Duration = TimeSpan.FromSeconds(8);

    /// <summary>
    /// Speed multiplier applied to affected entities inside the stasis dome (75% slow -> 0.25).
    /// </summary>
    [DataField, AutoNetworkedField]
    public float SpeedMultiplier = 0.25f;
}
