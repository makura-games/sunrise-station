namespace Content.Client._Sunrise.ClockworkCult;

/// <summary>Общий исходный цвет и активные культовые модификаторы цвета спрайта.</summary>
[RegisterComponent]
public sealed partial class ClockworkSpriteColorComponent : Component
{
    public Color OriginalColor;
    public bool Teleporting;
    public bool Petrified;
    public Color PetrifiedColor;
}
