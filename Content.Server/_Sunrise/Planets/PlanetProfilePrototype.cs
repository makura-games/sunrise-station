using Content.Shared._Sunrise.Parallax.Biomes.Layers;
using Content.Shared.Atmos;
using Content.Shared.Destructible.Thresholds;
using Robust.Shared.Noise;
using Robust.Shared.Prototypes;

namespace Content.Server._Sunrise.Planets;

/// <summary>
/// Описание планеты, на которую <see cref="PlanetSystem"/> ставит станцию: ландшафт, воздух, свет и точки интереса.
/// </summary>
[Prototype]
public sealed partial class PlanetProfilePrototype : IPrototype
{
    /// <inheritdoc/>
    [IdDataField]
    public string ID { get; private set; } = default!;

    /// <summary>
    /// Название карты. Его видят пилоты на консолях шаттлов.
    /// </summary>
    [DataField(required: true)]
    public LocId Name;

    /// <summary>
    /// Расстояние в тайлах от корпуса станции до края карты. Ноль - край не нужен.
    /// Сетки карты, которые оказались за краем, переезжают на отдельную карту.
    /// </summary>
    [DataField]
    public float Range = 200f;

    /// <summary>
    /// Ширина кольца вокруг корпуса, которое загружается заранее и не выгружается.
    /// </summary>
    [DataField]
    public int PreloadRange = 24;

    /// <summary>
    /// Зоны ландшафта от ближней к дальней.
    /// </summary>
    [DataField(required: true)]
    public List<BiomeZone> Zones = new();

    /// <summary>
    /// Шум, который изгибает границы зон.
    /// </summary>
    [DataField]
    public FastNoiseLite ZoneNoise = new(0);

    /// <summary>
    /// На сколько тайлов шум сдвигает границу зоны.
    /// </summary>
    [DataField]
    public float ZoneDistortion;

    /// <summary>
    /// Воздух на поверхности. Объём нужно указать явно, иначе давление будет нулевым.
    /// </summary>
    [DataField(required: true)]
    public GasMixture Atmosphere = default!;

    /// <summary>
    /// Постоянный цвет света на поверхности. Смены дня и ночи нет.
    /// </summary>
    [DataField]
    public Color MapLight = Color.Black;

    /// <summary>
    /// Можно ли сажать шаттлы только на маяки.
    /// </summary>
    [DataField]
    public bool BeaconsOnly;

    /// <summary>
    /// Компоненты, которые получает карта: погода, фауна и другое.
    /// </summary>
    [DataField]
    public ComponentRegistry Components = new();

    /// <summary>
    /// Точки интереса, которые появляются вместе с планетой.
    /// </summary>
    [DataField]
    public List<PlanetPoiEntry> Pois = new();
}

/// <summary>
/// Сколько точек одного вида ставить на планету.
/// </summary>
[DataDefinition]
public sealed partial class PlanetPoiEntry
{
    [DataField(required: true)]
    public ProtoId<PlanetPoiPrototype> Poi;

    /// <summary>
    /// Границы, между которыми случайно выбирается число точек.
    /// </summary>
    [DataField]
    public MinMax Count = new(1, 1);
}
