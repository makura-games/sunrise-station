using Content.Shared._Sunrise.ClockworkCult;
using Robust.Client.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.Client._Sunrise.ClockworkCult;

/// <summary>Отслеживает инициализированные слои раскрытия на конкретном экземпляре спрайта.</summary>
[RegisterComponent]
public sealed partial class ClockworkRevealVisualStateComponent : Component
{
    public SpriteComponent? Sprite;
    public ProtoId<ClockworkRevealVisualsPrototype>? Profile;
    public readonly Dictionary<ClockworkRevealLayer, ISpriteLayer> Layers = new();
}
