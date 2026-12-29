using System.Numerics;

namespace Content.Client._Sunrise.Throwing;

/// <summary>Хранит исходный масштаб и достигнутую фазу дуги текущего броска.</summary>
[RegisterComponent]
public sealed partial class ThrownFlightVisualComponent : Component
{
    public Vector2 OriginalScale;
    public float Progress;
}
