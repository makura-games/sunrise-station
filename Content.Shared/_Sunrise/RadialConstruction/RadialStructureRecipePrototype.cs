using Content.Shared.Construction.Prototypes;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Shared._Sunrise.RadialConstruction;

[Prototype]
public sealed partial class RadialStructureRecipePrototype : IPrototype
{
    /// <summary>Требуется свободная культовая область.</summary>
    [DataField]
    public bool RequiresFreeClockworkArea = false;

    /// <summary>Запрещает строительство когскарабеем.</summary>
    [DataField]
    public bool BlockCogscarabBuilder = false;

    [IdDataField]
    public string ID { get; private set; } = default!;

    /// <summary>
    /// Категория рецепта, например «ClockworkCult» или «BloodCult».
    /// </summary>
    [DataField(required: true)]
    public string Category = string.Empty;

    /// <summary>
    /// Необязательная подкатегория или вариант, например «Narsie», «Narbee», «Reaper».
    /// </summary>
    [DataField]
    public string? Subcategory;

    /// <summary>
    /// Локализованное название конструкции.
    /// </summary>
    [DataField(required: true)]
    public LocId Name = string.Empty;

    /// <summary>
    /// Иконка радиального меню.
    /// </summary>
    [DataField(required: true)]
    public SpriteSpecifier Icon = default!;

    /// <summary>
    /// Прототип строительства размещаемой конструкции.
    /// </summary>
    [DataField(required: true)]
    public ProtoId<ConstructionPrototype> ResultConstruction = default!;

    /// <summary>
    /// Прототип сущности, создаваемой строительством; обязателен при MaxCountPerMap.
    /// Используется для лимитов сущностей карты и фильтрации.
    /// </summary>
    [DataField]
    public EntProtoId? ResultPrototype;

    /// <summary>
    /// Предельное число экземпляров конструкции на карте.
    /// </summary>
    [DataField]
    public int? MaxCountPerMap;
}
