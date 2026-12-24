using System.Numerics;
using Content.Shared.Parallax.Biomes;
using Content.Shared.Parallax.Biomes.Layers;
using Robust.Shared.Noise;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._Sunrise.Parallax.Biomes.Layers;

/// <summary>
/// Подставляет шаблон биома по расстоянию до прямоугольника, например до корпуса станции.
/// </summary>
[Serializable, NetSerializable]
public sealed partial class BiomeZoneLayer : IBiomeLayer
{
    /// <summary>
    /// Шум, который изгибает границы зон.
    /// </summary>
    [DataField]
    public FastNoiseLite Noise { get; set; } = new(0);

    /// <inheritdoc/>
    public float Threshold => -1f;

    /// <inheritdoc/>
    public bool Invert => false;

    /// <summary>
    /// Прямоугольник в тайлах, от которого отсчитываются зоны. Правая и верхняя границы в него не входят.
    /// </summary>
    [DataField(required: true)]
    public Box2i Bounds;

    /// <summary>
    /// На сколько тайлов шум сдвигает границу зоны.
    /// </summary>
    [DataField]
    public float Distortion;

    /// <summary>
    /// Зоны от ближней к дальней.
    /// </summary>
    [DataField(required: true)]
    public List<BiomeZone> Zones = new();

    /// <summary>
    /// Расстояние от точки до прямоугольника в тайлах. Внутри него - ноль.
    /// </summary>
    public static float GetDistance(Box2i bounds, Vector2 position)
    {
        var x = MathF.Max(MathF.Max(bounds.Left - position.X, position.X - bounds.Right), 0f);
        var y = MathF.Max(MathF.Max(bounds.Bottom - position.Y, position.Y - bounds.Top), 0f);
        return MathF.Sqrt(x * x + y * y);
    }
}

/// <summary>
/// Одна зона <see cref="BiomeZoneLayer"/>.
/// </summary>
[DataDefinition, Serializable, NetSerializable]
public sealed partial class BiomeZone
{
    /// <summary>
    /// Имя, по которому другие системы узнают зону.
    /// </summary>
    [DataField("id", required: true)]
    public string ID = string.Empty;

    /// <summary>
    /// Расстояние в тайлах, на котором зона заканчивается. Пусто - зона тянется до края карты.
    /// </summary>
    [DataField]
    public float? MaxDistance;

    /// <summary>
    /// Шаблон, по которому строится ландшафт зоны.
    /// </summary>
    [DataField(required: true)]
    public ProtoId<BiomeTemplatePrototype> Biome;
}
