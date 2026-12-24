using Content.Shared.Maps;
using Content.Shared.Parallax.Biomes.Layers;
using Robust.Shared.Noise;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._Sunrise.Parallax.Biomes.Layers;

/// <summary>
/// Прогалина: там, где проходит шум, предыдущие слои не ставят ни сущностей, ни декалей.
/// </summary>
[Serializable, NetSerializable]
public sealed partial class BiomeClearingLayer : IBiomeWorldLayer
{
    /// <inheritdoc/>
    [DataField]
    public List<ProtoId<ContentTileDefinition>> AllowedTiles { get; private set; } = new();

    /// <inheritdoc/>
    [DataField]
    public FastNoiseLite Noise { get; private set; } = new(0);

    /// <inheritdoc/>
    [DataField]
    public float Threshold { get; private set; } = 0.5f;

    /// <inheritdoc/>
    [DataField]
    public bool Invert { get; private set; }
}
