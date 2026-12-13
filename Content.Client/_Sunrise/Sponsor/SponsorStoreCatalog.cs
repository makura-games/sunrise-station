using Content.Shared.Inventory;
using Content.Sunrise.Interfaces.Shared;

namespace Content.Client._Sunrise.Sponsor;

public enum SponsorStoreEntryKind : byte
{
    Item,
    Pack,
}

public enum SponsorStoreCategory : byte
{
    Items,
    Packs,
}

public enum SponsorStoreFilter : byte
{
    All,
    Purchasable,
    Owned,
    NotOwned,
}

/// <summary>
/// Порядок позиций витрины. Некупленное в любом порядке идёт раньше купленного.
/// </summary>
public enum SponsorStoreSort : byte
{
    PriceAscending,
    PriceDescending,
    Rarity,
    Name,
}

/// <summary>
/// Подраздел одежды по слоту, в который она надевается.
/// </summary>
public enum SponsorStoreEquipmentGroup : byte
{
    Other,
    Uniform,
    Outer,
    Head,
    Face,
    Neck,
    Back,
    Belt,
    Gloves,
    Shoes,
}

/// <summary>
/// Чем игрок уже владеет по позиции витрины. Значения упорядочены по силе: у предмета берётся старшее.
/// Покупку закрывает только <see cref="Owned"/>.
/// </summary>
public enum SponsorStoreOwnershipState : byte
{
    None,
    Suspended,
    Temporary,
    Subscription,
    Owned,
}

public interface ISponsorStoreTextSource
{
    string GetItemName(SponsorInventoryItemInfo item);

    string GetItemDescription(SponsorInventoryItemInfo item);

    string GetPackName(SponsorInventoryPackInfo pack);

    string GetPackDescription(SponsorInventoryPackInfo pack, int itemCount);
}

/// <summary>
/// Условия отбора позиций витрины.
/// </summary>
/// <param name="ItemKind">Ограничение по виду предмета; на наборы не действует.</param>
/// <param name="Balance">Баланс игрока или null, если он неизвестен: тогда купить нельзя ничего.</param>
/// <param name="ItemFilter">Дополнительный отбор предметов, например по подразделу или профессии; на наборы не действует.</param>
public readonly record struct SponsorStoreQuery(
    SponsorStoreCategory Category,
    SponsorStoreFilter Filter = SponsorStoreFilter.All,
    string? Search = null,
    SponsorInventoryItemKind? ItemKind = null,
    int? Balance = null,
    SponsorStoreSort Sort = SponsorStoreSort.PriceAscending,
    Func<SponsorInventoryItemInfo, bool>? ItemFilter = null);

/// <summary>
/// Сколько позиций продаётся в каждом разделе витрины без учёта поиска и отбора.
/// </summary>
public sealed class SponsorStoreSectionCounts
{
    public int Items;

    public int Packs;

    public readonly Dictionary<SponsorInventoryItemKind, int> Kinds = new();

    public readonly Dictionary<SponsorStoreEquipmentGroup, int> EquipmentGroups = new();
}

/// <summary>
/// Позиция витрины: продаваемый предмет или набор.
/// </summary>
/// <param name="AvailableUntil">Срок самой долгой действующей записи «до даты», если предмет доступен только временно.</param>
/// <param name="Rarity">Редкость предмета; у набора — старшая из редкостей его предметов.</param>
/// <param name="Network">Действует ли во всех проектах; у набора — только если таковы все его предметы.</param>
/// <param name="Items">Сам предмет или состав набора без повторов.</param>
/// <param name="OwnedItemCount">Сколько предметов из состава уже куплено навсегда.</param>
/// <param name="PlaytimeLocked">Предмет приостановлен требованием наигранного времени, а не окончанием подписки.</param>
public sealed record SponsorStoreEntry(
    SponsorStoreEntryKind Kind,
    string Id,
    string Name,
    string Description,
    int Price,
    SponsorStoreOwnershipState State,
    DateTime? AvailableUntil,
    SponsorInventoryRarity Rarity,
    bool Network,
    int[] IncludedInTiers,
    SponsorInventoryItemInfo[] Items,
    string[] ItemNames,
    SponsorInventoryItemInfo? PreviewItem,
    int OwnedItemCount,
    int TotalItemCount,
    bool PlaytimeLocked = false)
{
    public bool Owned => State == SponsorStoreOwnershipState.Owned;

    public string? ItemId => Kind == SponsorStoreEntryKind.Item ? Id : null;

    public string? PackId => Kind == SponsorStoreEntryKind.Pack ? Id : null;

    /// <summary>
    /// Часть набора уже куплена: набор всё равно продаётся за полную цену.
    /// </summary>
    public bool PartiallyOwned => Kind == SponsorStoreEntryKind.Pack && OwnedItemCount > 0 && !Owned;
}

/// <summary>
/// Модель витрины магазина: собирает позиции из каталога и снимка владения, отбирает и упорядочивает их.
/// От элементов интерфейса не зависит.
/// </summary>
public static class SponsorStoreCatalog
{
    public static List<SponsorStoreEntry> Build(
        SponsorInventoryCatalog catalog,
        SponsorInventoryOwnership ownership,
        ISponsorStoreTextSource text,
        SponsorStoreQuery query)
    {
        var entries = new List<SponsorStoreEntry>();

        if (query.Category == SponsorStoreCategory.Items)
        {
            foreach (var item in catalog.Items)
            {
                if (query.ItemKind is { } kind && item.Kind != kind)
                    continue;

                if (query.ItemFilter != null && !query.ItemFilter(item))
                    continue;

                if (CreateItemEntry(item, ownership, text) is { } entry && Matches(entry, query))
                    entries.Add(entry);
            }
        }
        else
        {
            foreach (var pack in catalog.Packs)
            {
                if (CreatePackEntry(pack, catalog, ownership, text) is { } entry && Matches(entry, query))
                    entries.Add(entry);
            }
        }

        var sort = query.Sort;
        entries.Sort((left, right) => Compare(left, right, sort));
        return entries;
    }

    /// <summary>
    /// Считает продаваемые позиции по разделам.
    /// </summary>
    /// <param name="equipmentGroupOf">Подраздел предмета одежды; без него одежда по подразделам не считается.</param>
    public static SponsorStoreSectionCounts CountSections(
        SponsorInventoryCatalog catalog,
        Func<SponsorInventoryItemInfo, SponsorStoreEquipmentGroup>? equipmentGroupOf = null)
    {
        var counts = new SponsorStoreSectionCounts();

        foreach (var item in catalog.Items)
        {
            if (!item.Purchasable)
                continue;

            counts.Items++;
            counts.Kinds[item.Kind] = counts.Kinds.GetValueOrDefault(item.Kind) + 1;

            if (item.Kind != SponsorInventoryItemKind.Equipment || equipmentGroupOf == null)
                continue;

            var group = equipmentGroupOf(item);
            counts.EquipmentGroups[group] = counts.EquipmentGroups.GetValueOrDefault(group) + 1;
        }

        foreach (var pack in catalog.Packs)
        {
            if (IsPackSellable(pack, catalog))
                counts.Packs++;
        }

        return counts;
    }

    /// <summary>
    /// Подраздел одежды по её слотам; у вещи на несколько слотов берётся первый по порядку проверок.
    /// </summary>
    public static SponsorStoreEquipmentGroup GetEquipmentGroup(SlotFlags slots)
    {
        if ((slots & SlotFlags.INNERCLOTHING) != 0)
            return SponsorStoreEquipmentGroup.Uniform;

        if ((slots & SlotFlags.OUTERCLOTHING) != 0)
            return SponsorStoreEquipmentGroup.Outer;

        if ((slots & SlotFlags.HEAD) != 0)
            return SponsorStoreEquipmentGroup.Head;

        if ((slots & (SlotFlags.MASK | SlotFlags.EYES | SlotFlags.EARS)) != 0)
            return SponsorStoreEquipmentGroup.Face;

        if ((slots & SlotFlags.NECK) != 0)
            return SponsorStoreEquipmentGroup.Neck;

        if ((slots & SlotFlags.BACK) != 0)
            return SponsorStoreEquipmentGroup.Back;

        if ((slots & SlotFlags.BELT) != 0)
            return SponsorStoreEquipmentGroup.Belt;

        if ((slots & SlotFlags.GLOVES) != 0)
            return SponsorStoreEquipmentGroup.Gloves;

        if ((slots & SlotFlags.FEET) != 0)
            return SponsorStoreEquipmentGroup.Shoes;

        return SponsorStoreEquipmentGroup.Other;
    }

    /// <summary>
    /// Возвращает позицию предмета или null, если предмет не продаётся.
    /// </summary>
    public static SponsorStoreEntry? CreateItemEntry(
        SponsorInventoryItemInfo item,
        SponsorInventoryOwnership ownership,
        ISponsorStoreTextSource text)
    {
        if (!item.Purchasable)
            return null;

        var state = GetItemState(ownership, item.Id, out var availableUntil, out var playtimeLocked);
        var name = text.GetItemName(item);

        return new SponsorStoreEntry(
            SponsorStoreEntryKind.Item,
            item.Id,
            name,
            text.GetItemDescription(item),
            item.Price,
            state,
            availableUntil,
            item.Rarity,
            item.Network,
            item.IncludedInTiers,
            new[] { item },
            new[] { name },
            item,
            state == SponsorStoreOwnershipState.Owned ? 1 : 0,
            1,
            playtimeLocked);
    }

    /// <summary>
    /// Возвращает позицию набора или null, если набор пуст либо ссылается на предмет вне каталога.
    /// </summary>
    public static SponsorStoreEntry? CreatePackEntry(
        SponsorInventoryPackInfo pack,
        SponsorInventoryCatalog catalog,
        SponsorInventoryOwnership ownership,
        ISponsorStoreTextSource text)
    {
        var items = new List<SponsorInventoryItemInfo>();
        var itemNames = new List<string>();
        var uniqueItemIds = new HashSet<string>();
        var ownedCount = 0;
        var rarity = SponsorInventoryRarity.Standard;
        var network = true;

        foreach (var itemId in pack.ItemIds)
        {
            if (!uniqueItemIds.Add(itemId))
                continue;

            if (!catalog.TryGetItem(itemId, out var item))
                return null;

            items.Add(item);
            itemNames.Add(text.GetItemName(item));
            network &= item.Network;

            if (item.Rarity > rarity)
                rarity = item.Rarity;

            // Купленным считается только бессрочная запись: предмет по подписке набор всё равно добавит навсегда.
            if (ownership.IsOwnedPermanently(item.Id))
                ownedCount++;
        }

        if (items.Count == 0)
            return null;

        catalog.TryGetItem(pack.PreviewItemId, out var previewItem);

        return new SponsorStoreEntry(
            SponsorStoreEntryKind.Pack,
            pack.Id,
            text.GetPackName(pack),
            text.GetPackDescription(pack, items.Count),
            pack.Price,
            ownedCount >= items.Count ? SponsorStoreOwnershipState.Owned : SponsorStoreOwnershipState.None,
            null,
            rarity,
            network,
            [],
            items.ToArray(),
            itemNames.ToArray(),
            previewItem,
            ownedCount,
            items.Count);
    }

    /// <summary>
    /// Старшее состояние владения среди записей предмета.
    /// </summary>
    /// <param name="playtimeLocked">Предмет приостановлен, и хотя бы одну его запись закрыло требование наигранного времени.</param>
    public static SponsorStoreOwnershipState GetItemState(
        SponsorInventoryOwnership ownership,
        string itemId,
        out DateTime? availableUntil,
        out bool playtimeLocked)
    {
        var state = SponsorStoreOwnershipState.None;
        availableUntil = null;
        playtimeLocked = false;

        foreach (var entry in ownership.GetEntries(itemId))
        {
            var entryState = GetEntryState(ownership, entry);
            if (entryState > state)
                state = entryState;

            if (entryState == SponsorStoreOwnershipState.Suspended && entry.PlaytimeLocked)
                playtimeLocked = true;

            if (entryState == SponsorStoreOwnershipState.Temporary &&
                entry.ExpiresAt is { } expiresAt &&
                (availableUntil == null || expiresAt > availableUntil))
            {
                availableUntil = expiresAt;
            }
        }

        if (state != SponsorStoreOwnershipState.Temporary)
            availableUntil = null;

        if (state != SponsorStoreOwnershipState.Suspended)
            playtimeLocked = false;

        return state;
    }

    public static bool Matches(SponsorStoreEntry entry, SponsorStoreQuery query)
    {
        return MatchesSearch(entry, query.Search) && MatchesFilter(entry, query.Filter, query.Balance);
    }

    public static bool MatchesSearch(SponsorStoreEntry entry, string? search)
    {
        if (string.IsNullOrWhiteSpace(search))
            return true;

        search = search.Trim();
        if (Contains(entry.Name, search) || Contains(entry.Description, search) || Contains(entry.Id, search))
            return true;

        if (entry.Kind != SponsorStoreEntryKind.Pack)
            return false;

        foreach (var itemName in entry.ItemNames)
        {
            if (Contains(itemName, search))
                return true;
        }

        return false;
    }

    public static bool MatchesFilter(SponsorStoreEntry entry, SponsorStoreFilter filter, int? balance)
    {
        return filter switch
        {
            SponsorStoreFilter.Purchasable => CanBuy(entry, balance),
            SponsorStoreFilter.Owned => entry.Owned,
            SponsorStoreFilter.NotOwned => !entry.Owned,
            _ => true,
        };
    }

    public static bool CanBuy(SponsorStoreEntry entry, int? balance)
    {
        return !entry.Owned && balance is { } value && value >= entry.Price;
    }

    /// <summary>
    /// Порядок витрины: сначала некупленное, затем по цене, названию и идентификатору.
    /// </summary>
    public static int Compare(SponsorStoreEntry left, SponsorStoreEntry right)
    {
        return Compare(left, right, SponsorStoreSort.PriceAscending);
    }

    /// <summary>
    /// Порядок витрины: сначала некупленное, затем выбранный признак, название и идентификатор.
    /// </summary>
    public static int Compare(SponsorStoreEntry left, SponsorStoreEntry right, SponsorStoreSort sort)
    {
        var comparison = left.Owned.CompareTo(right.Owned);
        if (comparison != 0)
            return comparison;

        comparison = sort switch
        {
            SponsorStoreSort.PriceAscending => left.Price.CompareTo(right.Price),
            SponsorStoreSort.PriceDescending => right.Price.CompareTo(left.Price),
            SponsorStoreSort.Rarity => right.Rarity.CompareTo(left.Rarity),
            _ => 0,
        };
        if (comparison != 0)
            return comparison;

        // Среди одной редкости дешёвое идёт раньше.
        if (sort == SponsorStoreSort.Rarity)
        {
            comparison = left.Price.CompareTo(right.Price);
            if (comparison != 0)
                return comparison;
        }

        comparison = string.Compare(left.Name, right.Name, StringComparison.OrdinalIgnoreCase);
        if (comparison != 0)
            return comparison;

        return string.CompareOrdinal(left.Id, right.Id);
    }

    // Повторяет условия CreatePackEntry, не собирая позицию.
    private static bool IsPackSellable(SponsorInventoryPackInfo pack, SponsorInventoryCatalog catalog)
    {
        if (pack.ItemIds.Length == 0)
            return false;

        foreach (var itemId in pack.ItemIds)
        {
            if (!catalog.TryGetItem(itemId, out _))
                return false;
        }

        return true;
    }

    private static SponsorStoreOwnershipState GetEntryState(
        SponsorInventoryOwnership ownership,
        SponsorInventoryEntry entry)
    {
        if (!ownership.IsEntryActive(entry))
        {
            return entry.Status == SponsorInventoryEntryStatus.Suspended
                ? SponsorStoreOwnershipState.Suspended
                : SponsorStoreOwnershipState.None;
        }

        return entry.OwnershipType switch
        {
            SponsorInventoryOwnershipType.Permanent => SponsorStoreOwnershipState.Owned,
            SponsorInventoryOwnershipType.Subscription => SponsorStoreOwnershipState.Subscription,
            _ => SponsorStoreOwnershipState.Temporary,
        };
    }

    private static bool Contains(string text, string search)
    {
        return text.Contains(search, StringComparison.OrdinalIgnoreCase);
    }
}
