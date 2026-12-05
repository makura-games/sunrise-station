using Robust.Shared.Utility;
using Robust.Client.GameObjects;

namespace Content.Client._Sunrise.ClockworkCult;

/// <summary>Применённый пресет заводной рамки ядра ИИ.</summary>
[RegisterComponent]
public sealed partial class ClockworkAiCoreVisualStateComponent : Component
{
    public ResPath? RsiPath;
    public string? State;
    public ISpriteLayer? FrameLayer;
}
