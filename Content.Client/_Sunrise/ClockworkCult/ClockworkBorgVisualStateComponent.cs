using Robust.Client.GameObjects;
using Robust.Shared.Utility;

namespace Content.Client._Sunrise.ClockworkCult;

/// <summary>Исходная видимость слоёв, скрытых заводной оболочкой.</summary>
[RegisterComponent]
public sealed partial class ClockworkBorgVisualStateComponent : Component
{
    public readonly Dictionary<ISpriteLayer, bool> HiddenLayers = new();

    public ResPath? RsiPath;
    public string? BodyState;
    public string? MovementState;
    public PrototypeLayerData? IdleData;
    public PrototypeLayerData? MovingData;
    public bool? IsMoving;
    public SpriteComponent? Sprite;
    public ISpriteLayer? BodyLayer;
}
