namespace Content.Client._Sunrise.TimeDilation;

/// <summary>Границы видимого отрезка RSI и текущая фаза цикла луча.</summary>
[RegisterComponent]
public sealed partial class TimeDilatedBeamAnimationComponent : Component
{
    internal float Start;
    internal float End;
    internal float Phase;
}
