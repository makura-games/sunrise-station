using Robust.Shared.GameStates;

namespace Content.Shared._Sunrise.ClockworkCult.Components;

/// <summary>Задаёт серверное время начала свечения Сердца Ратвара.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, AutoGenerateComponentPause]
public sealed partial class ClockworkHeartPulseComponent : Component
{
    [AutoNetworkedField, AutoPausedField]
    public TimeSpan? StartTime;
}
