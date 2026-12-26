// ReSharper disable once CheckNamespace
namespace Content.Shared.Maps;

public sealed partial class ContentTileDefinition
{
    /// <summary>
    /// Сквозь тайл виден космос, как у стеклянного пола. Постобработка не считает его освещённым полом.
    /// </summary>
    [DataField]
    public bool ShowsSpace { get; private set; }

    /// <summary>
    /// Глянцевость тайла: 0 — матовый пол, 1 — зеркальная полировка. Глянцевый пол отражает свет ламп.
    /// </summary>
    [DataField]
    public float Shine { get; private set; }
}
