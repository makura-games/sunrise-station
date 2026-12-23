using Content.Client.Parallax;
using ActiveSkyEffect = Content.Client._Sunrise.Parallax.SkyEffectSystem.ActiveSkyEffect;

namespace Content.Client._Sunrise.Parallax;

/// <summary>
/// Слои карты сортируются при загрузке. Для каждого viewport запоминаем, между какими слоями
/// рисовать эффекты. Вес и время эффекта берутся из текущего кадра по исходному индексу.
/// </summary>
internal sealed class ParallaxDrawOrder
{
    private ParallaxLayerPrepared[]? _layers;
    private readonly List<EffectPlacement> _effects = [];

    public IReadOnlyList<EffectPlacement> Effects => _effects;

    /// <summary>
    /// Эффекты до этого индекса входят в кеш карты, остальные рисуются поверх него.
    /// </summary>
    public int OverlayStart { get; private set; }

    public static void SortLayers(List<ParallaxLayerPrepared> layers)
    {
        layers.Sort(static (a, b) =>
        {
            var depth = a.Config.DrawDepth.CompareTo(b.Config.DrawDepth);
            return depth != 0 ? depth : a.SourceIndex.CompareTo(b.SourceIndex);
        });
    }

    /// <returns>Нужно ли обновить кеш после изменения слоёв или состава эффектов.</returns>
    public bool Update(ParallaxLayerPrepared[] layers, IReadOnlyList<ActiveSkyEffect> effects)
    {
        if (ReferenceEquals(_layers, layers) && Matches(effects))
            return false;

        _layers = layers;
        _effects.Clear();
        for (var i = 0; i < effects.Count; i++)
        {
            var active = effects[i];
            _effects.Add(new EffectPlacement(i, active.Id, active.Effect.DrawDepth, layers.Length));
        }

        _effects.Sort(static (a, b) =>
        {
            var depth = a.Depth.CompareTo(b.Depth);
            return depth != 0 ? depth : a.Id.CompareTo(b.Id);
        });

        // Обе последовательности отсортированы. Слой карты при равенстве рисуется первым.
        var layer = 0;
        for (OverlayStart = 0; OverlayStart < _effects.Count; OverlayStart++)
        {
            var effect = _effects[OverlayStart];
            while (layer < layers.Length && layers[layer].Config.DrawDepth <= effect.Depth)
                layer++;

            if (layer == layers.Length)
                break;

            _effects[OverlayStart] = effect with { BeforeLayer = layer };
        }

        return true;
    }

    private bool Matches(IReadOnlyList<ActiveSkyEffect> effects)
    {
        if (effects.Count != _effects.Count)
            return false;

        foreach (var placed in _effects)
        {
            var active = effects[placed.SourceIndex];
            if (placed.Id != active.Id || placed.Depth != active.Effect.DrawDepth)
                return false;
        }

        return true;
    }

    internal readonly record struct EffectPlacement(int SourceIndex, int Id, int Depth, int BeforeLayer);
}
