using Content.Shared.Construction.Prototypes;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Shared._Sunrise.RadialConstruction;

[Prototype]
public sealed partial class RadialStructureRecipePrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    /// <summary>
    /// Recipe category (e.g. "ClockworkCult" or "BloodCult").
    /// </summary>
    [DataField(required: true)]
    public string Category = string.Empty;

    /// <summary>
    /// Optional subcategory / variant (e.g. "Narsie", "Narbee", "Reaper").
    /// </summary>
    [DataField]
    public string? Subcategory;

    /// <summary>
    /// Localized structure name.
    /// </summary>
    [DataField(required: true)]
    public LocId Name = string.Empty;

    /// <summary>
    /// Radial menu icon.
    /// </summary>
    [DataField(required: true)]
    public SpriteSpecifier Icon = default!;

    /// <summary>
    /// Construction prototype ID of the structure to place.
    /// </summary>
    [DataField(required: true)]
    public ProtoId<ConstructionPrototype> ResultConstruction = default!;

    /// <summary>
    /// Optional direct prototype ID of the entity produced by this construction.
    /// Used for map entity limits and filtering.
    /// </summary>
    [DataField]
    public EntProtoId? ResultPrototype;

    /// <summary>
    /// Maximum allowed count of instances of this structure per map.
    /// </summary>
    [DataField]
    public int? MaxCountPerMap;
}
