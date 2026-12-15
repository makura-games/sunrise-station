using Content.Sunrise.Interfaces.Shared;

namespace Content.Client._Sunrise.SponsorInventory;

/// <summary>
/// Подписи спонсорского инвентаря, общие для окна инвентаря и магазина.
/// </summary>
public static class SponsorInventoryUiText
{
    public const string SuspendedKey = "sunrise-inventory-entry-suspended";
    public const string SuspendedPlaytimeKey = "sunrise-inventory-entry-playtime";
    public const string SuspendedPlaytimeHoursKey = "sunrise-inventory-entry-playtime-hours";

    private const string DateFormat = "dd.MM.yyyy HH:mm";

    /// <summary>
    /// Название с заглавной буквы: у многих прототипов имена написаны строчными.
    /// </summary>
    public static string CapitalizeName(string name)
    {
        if (name.Length == 0 || !char.IsLower(name[0]))
            return name;

        return string.Concat(char.ToUpperInvariant(name[0]).ToString(), name.Substring(1));
    }

    public static string GetKindName(SponsorInventoryItemKind kind)
    {
        return Loc.GetString(kind switch
        {
            SponsorInventoryItemKind.Species => "sunrise-inventory-kind-species",
            SponsorInventoryItemKind.Marking => "sunrise-inventory-kind-marking",
            SponsorInventoryItemKind.Voice => "sunrise-inventory-kind-voice",
            SponsorInventoryItemKind.GhostTheme => "sunrise-inventory-kind-ghost-theme",
            SponsorInventoryItemKind.Pet => "sunrise-inventory-kind-pet",
            _ => "sunrise-inventory-kind-equipment",
        });
    }

    public static string GetRarityName(SponsorInventoryRarity rarity)
    {
        return Loc.GetString(rarity switch
        {
            SponsorInventoryRarity.Rare => "sunrise-inventory-rarity-rare",
            SponsorInventoryRarity.Mythic => "sunrise-inventory-rarity-mythic",
            SponsorInventoryRarity.Legendary => "sunrise-inventory-rarity-legendary",
            _ => "sunrise-inventory-rarity-standard",
        });
    }

    public static string GetSourceName(SponsorInventoryEntrySource source)
    {
        return Loc.GetString(source switch
        {
            SponsorInventoryEntrySource.Subscription => "sunrise-inventory-entry-source-subscription",
            SponsorInventoryEntrySource.BattlePass => "sunrise-inventory-entry-source-battle-pass",
            SponsorInventoryEntrySource.Compensation => "sunrise-inventory-entry-source-compensation",
            SponsorInventoryEntrySource.Manual => "sunrise-inventory-entry-source-manual",
            _ => "sunrise-inventory-entry-source-purchase",
        });
    }

    /// <summary>
    /// Где действует предмет: сетевой — во всех проектах, проектный — только в этом.
    /// </summary>
    public static string GetScopeText(bool network)
    {
        return Loc.GetString(network
            ? "sunrise-inventory-scope-network"
            : "sunrise-inventory-scope-project");
    }

    /// <summary>
    /// Тип владения записи: «навсегда», «до даты» или «по подписке».
    /// </summary>
    public static string GetOwnershipText(SponsorInventoryEntry entry)
    {
        switch (entry.OwnershipType)
        {
            case SponsorInventoryOwnershipType.Subscription:
                return Loc.GetString("sunrise-inventory-ownership-subscription");

            case SponsorInventoryOwnershipType.UntilDate when entry.ExpiresAt is { } expiresAt:
                return Loc.GetString("sunrise-inventory-ownership-until", ("date", FormatDate(expiresAt)));

            case SponsorInventoryOwnershipType.UntilDate:
                return Loc.GetString("sunrise-inventory-ownership-temporary");

            default:
                return Loc.GetString("sunrise-inventory-ownership-permanent");
        }
    }

    /// <summary>
    /// Почему приостановленная запись недоступна: до продления подписки или до набора наигранного времени.
    /// </summary>
    /// <param name="playtimeLocked">Запись закрыта требованием наигранного времени, а не сайтом.</param>
    public static string GetSuspendedText(bool playtimeLocked, SponsorPlaytimeProgress? playtime)
    {
        var key = GetSuspendedTextKey(playtimeLocked, playtime);
        return playtime is { } progress && key == SuspendedPlaytimeHoursKey
            ? Loc.GetString(key, ("current", progress.CurrentHours), ("required", progress.RequiredHours))
            : Loc.GetString(key);
    }

    /// <summary>
    /// Ключ локализации для <see cref="GetSuspendedText"/>; числа подставляются, только когда клиент их знает.
    /// </summary>
    public static string GetSuspendedTextKey(bool playtimeLocked, SponsorPlaytimeProgress? playtime)
    {
        if (!playtimeLocked)
            return SuspendedKey;

        return playtime == null ? SuspendedPlaytimeKey : SuspendedPlaytimeHoursKey;
    }

    /// <summary>
    /// Момент времени сервера (UTC) в часовом поясе игрока.
    /// </summary>
    public static string FormatDate(DateTime utc)
    {
        return DateTime.SpecifyKind(utc, DateTimeKind.Utc).ToLocalTime().ToString(DateFormat);
    }
}
