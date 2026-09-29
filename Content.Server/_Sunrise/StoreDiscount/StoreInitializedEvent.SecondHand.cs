#pragma warning disable IDE0130
namespace Content.Server.StoreDiscount.Systems;

public partial record struct StoreInitializedEvent
{
    /// <summary>
    /// Enables the Sunrise second-hand tab for this store initialization.
    /// </summary>
    public bool UseSecondHand { get; init; }
}
