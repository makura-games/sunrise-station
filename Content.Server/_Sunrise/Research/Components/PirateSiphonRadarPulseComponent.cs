namespace Content.Server._Sunrise.Research.Components;

/// <summary>
/// Отмечает сигнал сифона, размер которого временно пульсирует на радаре.
/// </summary>
[RegisterComponent]
public sealed partial class PirateSiphonRadarPulseComponent : Component
{
    /// <summary>
    /// Время окончания пульсации.
    /// </summary>
    public TimeSpan EndsAt;

    /// <summary>
    /// Исходный масштаб сигнала на радаре.
    /// </summary>
    public float BaseScale;
}
