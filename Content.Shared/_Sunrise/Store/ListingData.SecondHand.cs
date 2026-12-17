using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

#pragma warning disable IDE0130
namespace Content.Shared.Store;

public partial class ListingData
{
    /// <summary>
    /// Optional Sunrise category used to populate the second-hand uplink tab.
    /// </summary>
    [DataField]
    public ProtoId<SecondHandCategoryPrototype>? SecondHandCategory;
}

public sealed partial class DiscountCategoryPrototype : IWeightedCategory
{
}
