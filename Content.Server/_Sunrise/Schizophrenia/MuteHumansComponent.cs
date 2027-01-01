namespace Content.Server._Sunrise.Schizophrenia;

/// <summary>
/// Временное состояние заглушения речи и радио других персонажей для цели.
/// </summary>
[RegisterComponent]
public sealed partial class MuteHumansComponent : Component
{
    /// <summary>
    /// Время, когда заглушение должно закончиться.
    /// </summary>
    public TimeSpan EndTime;
}
