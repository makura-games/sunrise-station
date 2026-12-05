using Robust.Client.GameObjects;
using Robust.Client.Graphics;

namespace Content.Client._Sunrise.ClockworkCult;

/// <summary>Исходный слой глаз для восстановления внешности шасси.</summary>
[RegisterComponent]
public sealed partial class ClockworkBorgEyeVisualStateComponent : Component
{
    public ISpriteLayer? OriginalLayer;
    public RSI? OriginalRsi;
    public RSI? OverrideRsi;
}
