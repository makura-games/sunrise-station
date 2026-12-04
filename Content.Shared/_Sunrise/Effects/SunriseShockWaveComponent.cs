using Robust.Shared.GameStates;

namespace Content.Shared._Sunrise.Effects;

/// <summary>Задаёт локальное искажение экрана от расширяющейся ударной волны.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, AutoGenerateComponentPause]
public sealed partial class SunriseShockWaveComponent : Component
{
    [DataField(required: true), AutoNetworkedField]
    public float Radius;

    [DataField, AutoNetworkedField]
    public float Strength = 0.18f;

    [AutoNetworkedField]
    public float Duration;

    [AutoNetworkedField, AutoPausedField]
    public TimeSpan StartTime;
}
