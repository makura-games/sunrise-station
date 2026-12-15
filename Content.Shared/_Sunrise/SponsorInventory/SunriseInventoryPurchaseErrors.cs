using Content.Sunrise.Interfaces.Shared;

namespace Content.Shared._Sunrise.SponsorInventory;

/// <summary>
/// Тексты ошибок покупки для игрока.
/// </summary>
public static class SunriseInventoryPurchaseErrors
{
    public static LocId GetMessage(SponsorInventoryPurchaseError error)
    {
        return error switch
        {
            SponsorInventoryPurchaseError.UnknownItem => "donation-terminal-inventory-purchase-error-unknown-item",
            SponsorInventoryPurchaseError.UnknownPack => "donation-terminal-inventory-purchase-error-unknown-pack",
            SponsorInventoryPurchaseError.ItemNotPurchasable => "donation-terminal-inventory-purchase-error-item-not-purchasable",
            SponsorInventoryPurchaseError.AlreadyOwned => "donation-terminal-inventory-purchase-error-already-owned",
            SponsorInventoryPurchaseError.InsufficientBalance => "donation-terminal-inventory-purchase-error-insufficient-balance",
            SponsorInventoryPurchaseError.IdempotencyConflict => "donation-terminal-inventory-purchase-error-idempotency-conflict",
            SponsorInventoryPurchaseError.InvalidRequest => "donation-terminal-inventory-purchase-error-invalid-request",
            SponsorInventoryPurchaseError.Timeout => "donation-terminal-inventory-purchase-error-outcome-unknown",
            SponsorInventoryPurchaseError.OutcomeUnknown => "donation-terminal-inventory-purchase-error-outcome-unknown",
            SponsorInventoryPurchaseError.Busy => "donation-terminal-inventory-purchase-error-busy",
            SponsorInventoryPurchaseError.RateLimited => "donation-terminal-inventory-purchase-error-rate-limited",
            SponsorInventoryPurchaseError.Unavailable => "donation-terminal-inventory-purchase-error-unavailable",
            _ => "donation-terminal-inventory-purchase-error-unknown",
        };
    }

    /// <summary>
    /// Неизвестный исход покупки.
    /// </summary>
    public static bool IsOutcomeUnknown(SponsorInventoryPurchaseError error)
    {
        return error is SponsorInventoryPurchaseError.Timeout or SponsorInventoryPurchaseError.OutcomeUnknown;
    }

    /// <summary>
    /// Должен ли клиент повторять попытку с прежним ключом идемпотентности:
    /// запрос либо не дошёл до сайта, либо его исход неизвестен.
    /// </summary>
    public static bool KeepsIdempotencyKey(SponsorInventoryPurchaseError error)
    {
        return IsOutcomeUnknown(error) ||
               error is SponsorInventoryPurchaseError.Busy
                   or SponsorInventoryPurchaseError.RateLimited
                   or SponsorInventoryPurchaseError.Unavailable;
    }
}
