using Content.Shared.Materials;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Shared._Sunrise.FactionWorkshop;

[Prototype]
public sealed partial class WorkshopRecipePrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    /// <summary>
    /// Category of workshop this recipe belongs to (e.g. "ClockworkCult", "BloodCult", "FleshCult").
    /// </summary>
    [DataField(required: true)]
    public string Category = string.Empty;

    /// <summary>
    /// Optional subcategory / tab in the UI (e.g. "Weapon", "Clothing", "Consumables").
    /// </summary>
    [DataField]
    public string SubCategory = string.Empty;

    /// <summary>
    /// Localized name of the recipe or item.
    /// </summary>
    [DataField(required: true)]
    public LocId Name = string.Empty;

    /// <summary>
    /// Localized description of the recipe.
    /// </summary>
    [DataField]
    public LocId? Description;

    /// <summary>
    /// Menu icon for this recipe.
    /// </summary>
    [DataField(required: true)]
    public SpriteSpecifier Icon = default!;

    /// <summary>
    /// Entities produced upon successful craft.
    /// </summary>
    [DataField(required: true)]
    public List<EntProtoId> Products = new();

    /// <summary>
    /// Required materials to craft this recipe.
    /// </summary>
    [DataField]
    public Dictionary<ProtoId<MaterialPrototype>, int> MaterialCosts = new();

    /// <summary>
    /// Power cost required from the faction power pool.
    /// </summary>
    [DataField]
    public int PowerCost;

    /// <summary>
    /// Cooldown or craft delay.
    /// </summary>
    [DataField("craftTime")]
    public TimeSpan CraftTime = TimeSpan.FromSeconds(2);

    [DataField("craftDelay")]
    public TimeSpan CraftDelay
    {
        get => CraftTime;
        set => CraftTime = value;
    }
}
