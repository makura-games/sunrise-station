using Content.Shared.Maps;
using Robust.Shared.Prototypes;

namespace Content.Server._Sunrise.TileLayouts;

/// <summary>
/// Небольшая постройка, нарисованная текстом: один символ - один тайл. Ставит её <see cref="TileLayoutSystem"/>.
/// </summary>
[Prototype]
public sealed partial class TileLayoutPrototype : IPrototype
{
    /// <summary>
    /// Символ клетки, которую постройка не трогает. В легенде его быть не должно.
    /// </summary>
    public const char Untouched = ' ';

    /// <inheritdoc/>
    [IdDataField]
    public string ID { get; private set; } = default!;

    /// <summary>
    /// Строки одинаковой длины сверху вниз: первая - северная.
    /// </summary>
    [DataField(required: true)]
    public List<string> Rows = new();

    /// <summary>
    /// Что стоит на клетке с этим символом.
    /// </summary>
    [DataField(required: true)]
    public Dictionary<char, TileLayoutCell> Legend = new();
}

/// <summary>
/// Содержимое клетки постройки.
/// </summary>
[DataDefinition]
public sealed partial class TileLayoutCell
{
    /// <summary>
    /// Пол. Если не указан, остаётся тот, что был.
    /// </summary>
    [DataField]
    public ProtoId<ContentTileDefinition>? Tile;

    /// <summary>
    /// Сущности в центре клетки.
    /// </summary>
    [DataField]
    public List<EntProtoId> Entities = new();

    /// <summary>
    /// Есть ли над клеткой крыша. Она укрывает от погоды.
    /// </summary>
    [DataField]
    public bool Roof;
}
