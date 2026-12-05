using Robust.Client.GameObjects;

namespace Content.Client._Sunrise.ClockworkCult;

/// <summary>Исходные объекты слоёв шасси, выбранные явной конфигурацией при инициализации.</summary>
[RegisterComponent]
public sealed partial class ClockworkBorgChassisLayersComponent : Component
{
    public readonly Dictionary<object, ISpriteLayer> Layers = new();
}
