using Robust.Shared.GameStates;
using Robust.Shared.Serialization;

namespace Content.Shared._Sunrise.Lathe;

/// <summary>
/// Хранит состояние прогресса печати для сетевого отображения индикатора.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class SunriseLatheProgressComponent : Component
{
    [AutoNetworkedField]
    public TimeSpan StartTime;

    [AutoNetworkedField]
    public TimeSpan EndTime;

    /// <summary>
    /// Время, до которого показывается состояние прерывания.
    /// </summary>
    public TimeSpan InterruptedUntil;

    [AutoNetworkedField]
    public SunriseLatheProgressState State;
}

[Serializable, NetSerializable]
public enum SunriseLatheProgressState : byte
{
    Idle,
    Running,
    Interrupted,
}
