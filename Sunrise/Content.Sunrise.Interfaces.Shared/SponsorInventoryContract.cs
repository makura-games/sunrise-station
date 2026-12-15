using System.Diagnostics.CodeAnalysis;

namespace Content.Sunrise.Interfaces.Shared;

/// <summary>
/// Точные строковые значения перечислений из контракта API спонсорского инвентаря.
/// </summary>
public static class SponsorInventoryContract
{
    public static bool TryParseKind(string? value, out SponsorInventoryItemKind kind)
    {
        switch (value)
        {
            case "equipment":
                kind = SponsorInventoryItemKind.Equipment;
                return true;
            case "species":
                kind = SponsorInventoryItemKind.Species;
                return true;
            case "marking":
                kind = SponsorInventoryItemKind.Marking;
                return true;
            case "voice":
                kind = SponsorInventoryItemKind.Voice;
                return true;
            case "ghostTheme":
                kind = SponsorInventoryItemKind.GhostTheme;
                return true;
            case "pet":
                kind = SponsorInventoryItemKind.Pet;
                return true;
            default:
                kind = default;
                return false;
        }
    }

    public static string ToContractString(SponsorInventoryItemKind kind)
    {
        return kind switch
        {
            SponsorInventoryItemKind.Equipment => "equipment",
            SponsorInventoryItemKind.Species => "species",
            SponsorInventoryItemKind.Marking => "marking",
            SponsorInventoryItemKind.Voice => "voice",
            SponsorInventoryItemKind.GhostTheme => "ghostTheme",
            SponsorInventoryItemKind.Pet => "pet",
            _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null),
        };
    }

    public static bool TryParseRarity(string? value, out SponsorInventoryRarity rarity)
    {
        switch (value)
        {
            case "standard":
                rarity = SponsorInventoryRarity.Standard;
                return true;
            case "rare":
                rarity = SponsorInventoryRarity.Rare;
                return true;
            case "mythic":
                rarity = SponsorInventoryRarity.Mythic;
                return true;
            case "legendary":
                rarity = SponsorInventoryRarity.Legendary;
                return true;
            default:
                rarity = default;
                return false;
        }
    }

    public static string ToContractString(SponsorInventoryRarity rarity)
    {
        return rarity switch
        {
            SponsorInventoryRarity.Standard => "standard",
            SponsorInventoryRarity.Rare => "rare",
            SponsorInventoryRarity.Mythic => "mythic",
            SponsorInventoryRarity.Legendary => "legendary",
            _ => throw new ArgumentOutOfRangeException(nameof(rarity), rarity, null),
        };
    }

    public static bool TryParseSource(string? value, out SponsorInventoryEntrySource source)
    {
        switch (value)
        {
            case "purchase":
                source = SponsorInventoryEntrySource.Purchase;
                return true;
            case "subscription":
                source = SponsorInventoryEntrySource.Subscription;
                return true;
            case "battle_pass":
                source = SponsorInventoryEntrySource.BattlePass;
                return true;
            case "compensation":
                source = SponsorInventoryEntrySource.Compensation;
                return true;
            case "manual":
                source = SponsorInventoryEntrySource.Manual;
                return true;
            default:
                source = default;
                return false;
        }
    }

    public static string ToContractString(SponsorInventoryEntrySource source)
    {
        return source switch
        {
            SponsorInventoryEntrySource.Purchase => "purchase",
            SponsorInventoryEntrySource.Subscription => "subscription",
            SponsorInventoryEntrySource.BattlePass => "battle_pass",
            SponsorInventoryEntrySource.Compensation => "compensation",
            SponsorInventoryEntrySource.Manual => "manual",
            _ => throw new ArgumentOutOfRangeException(nameof(source), source, null),
        };
    }

    public static bool TryParseOwnershipType(string? value, out SponsorInventoryOwnershipType ownershipType)
    {
        switch (value)
        {
            case "permanent":
                ownershipType = SponsorInventoryOwnershipType.Permanent;
                return true;
            case "until_date":
                ownershipType = SponsorInventoryOwnershipType.UntilDate;
                return true;
            case "subscription":
                ownershipType = SponsorInventoryOwnershipType.Subscription;
                return true;
            default:
                ownershipType = default;
                return false;
        }
    }

    public static string ToContractString(SponsorInventoryOwnershipType ownershipType)
    {
        return ownershipType switch
        {
            SponsorInventoryOwnershipType.Permanent => "permanent",
            SponsorInventoryOwnershipType.UntilDate => "until_date",
            SponsorInventoryOwnershipType.Subscription => "subscription",
            _ => throw new ArgumentOutOfRangeException(nameof(ownershipType), ownershipType, null),
        };
    }

    public static bool TryParseStatus(string? value, out SponsorInventoryEntryStatus status)
    {
        switch (value)
        {
            case "active":
                status = SponsorInventoryEntryStatus.Active;
                return true;
            case "suspended":
                status = SponsorInventoryEntryStatus.Suspended;
                return true;
            case "expired":
                status = SponsorInventoryEntryStatus.Expired;
                return true;
            case "revoked":
                status = SponsorInventoryEntryStatus.Revoked;
                return true;
            default:
                status = default;
                return false;
        }
    }

    public static string ToContractString(SponsorInventoryEntryStatus status)
    {
        return status switch
        {
            SponsorInventoryEntryStatus.Active => "active",
            SponsorInventoryEntryStatus.Suspended => "suspended",
            SponsorInventoryEntryStatus.Expired => "expired",
            SponsorInventoryEntryStatus.Revoked => "revoked",
            _ => throw new ArgumentOutOfRangeException(nameof(status), status, null),
        };
    }

    public static bool TryParseScope(string? value, out SponsorInventoryEntryScope scope)
    {
        switch (value)
        {
            case "projects":
                scope = SponsorInventoryEntryScope.Projects;
                return true;
            case "network":
                scope = SponsorInventoryEntryScope.Network;
                return true;
            default:
                scope = default;
                return false;
        }
    }

    public static string ToContractString(SponsorInventoryEntryScope scope)
    {
        return scope switch
        {
            SponsorInventoryEntryScope.Projects => "projects",
            SponsorInventoryEntryScope.Network => "network",
            _ => throw new ArgumentOutOfRangeException(nameof(scope), scope, null),
        };
    }

    /// <summary>
    /// Разбирает код ошибки покупки из ответа сайта; локальные коды игры сюда не входят.
    /// </summary>
    public static bool TryParsePurchaseError(string? value, out SponsorInventoryPurchaseError error)
    {
        switch (value)
        {
            case "unknown-item":
                error = SponsorInventoryPurchaseError.UnknownItem;
                return true;
            case "unknown-pack":
                error = SponsorInventoryPurchaseError.UnknownPack;
                return true;
            case "item-not-purchasable":
                error = SponsorInventoryPurchaseError.ItemNotPurchasable;
                return true;
            case "already-owned":
                error = SponsorInventoryPurchaseError.AlreadyOwned;
                return true;
            case "insufficient-balance":
                error = SponsorInventoryPurchaseError.InsufficientBalance;
                return true;
            case "idempotency-conflict":
                error = SponsorInventoryPurchaseError.IdempotencyConflict;
                return true;
            case "invalid-request":
                error = SponsorInventoryPurchaseError.InvalidRequest;
                return true;
            default:
                error = SponsorInventoryPurchaseError.Unknown;
                return false;
        }
    }

    /// <summary>
    /// Возвращает строку контракта для кода ошибки сайта или null для локальных кодов игры.
    /// </summary>
    public static bool TryGetContractString(
        SponsorInventoryPurchaseError error,
        [NotNullWhen(true)] out string? value)
    {
        value = error switch
        {
            SponsorInventoryPurchaseError.UnknownItem => "unknown-item",
            SponsorInventoryPurchaseError.UnknownPack => "unknown-pack",
            SponsorInventoryPurchaseError.ItemNotPurchasable => "item-not-purchasable",
            SponsorInventoryPurchaseError.AlreadyOwned => "already-owned",
            SponsorInventoryPurchaseError.InsufficientBalance => "insufficient-balance",
            SponsorInventoryPurchaseError.IdempotencyConflict => "idempotency-conflict",
            SponsorInventoryPurchaseError.InvalidRequest => "invalid-request",
            _ => null,
        };

        return value != null;
    }
}
