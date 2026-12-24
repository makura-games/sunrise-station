using Content.Shared.Maps;
using Content.Shared.Parallax.Biomes.Layers;
using Robust.Shared.Noise;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._Sunrise.Parallax.Biomes.Layers;

/// <summary>
/// Порода с жилами: рудой, лавовыми озёрами. Жила заменяет саму породу, поэтому проходов она не перекрывает.
/// </summary>
[Serializable, NetSerializable]
public sealed partial class BiomeVeinLayer : IBiomeWorldLayer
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

    /// <summary>
    /// Искажает координаты перед чтением <see cref="Noise"/>. Без него ячеистый шум даёт ровные, прямые проходы.
    /// </summary>
    [DataField]
    public FastNoiseLite? Warp;

    /// <summary>
    /// Обычная порода.
    /// </summary>
    [DataField(required: true)]
    public EntProtoId Entity;

    /// <summary>
    /// Жилы. Породу заменяет первая, чей шум прошёл порог, поэтому редкие идут раньше частых.
    /// </summary>
    [DataField]
    public List<BiomeVein> Veins = new();
}

/// <summary>
/// Одна жила <see cref="BiomeVeinLayer"/>.
/// </summary>
[DataDefinition, Serializable, NetSerializable]
public sealed partial class BiomeVein
{
    /// <summary>
    /// Шум, по которому жила расходится в породе.
    /// </summary>
    [DataField]
    public FastNoiseLite Noise = new(0);

    /// <summary>
    /// Порода становится жилой там, где шум не ниже этого значения.
    /// </summary>
    [DataField]
    public float Threshold = 0.5f;

    /// <summary>
    /// Что стоит вместо обычной породы.
    /// </summary>
    [DataField(required: true)]
    public EntProtoId Entity;
}
