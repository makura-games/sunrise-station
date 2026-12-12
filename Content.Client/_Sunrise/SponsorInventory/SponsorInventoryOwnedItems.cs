using Content.Sunrise.Interfaces.Shared;

namespace Content.Client._Sunrise.SponsorInventory;

/// <summary>
/// Предмет вкладки «Мои предметы» со всеми его записями владения.
/// </summary>
/// <param name="Entries">Действующие и приостановленные записи: сначала действующие, бессрочные раньше срочных.</param>
/// <param name="Active">Есть хотя бы одна действующая запись; иначе все записи приостановлены.</param>
public sealed record SponsorInventoryOwnedItem(
    SponsorInventoryItemInfo Item,
    string Name,
    IReadOnlyList<SponsorInventoryEntry> Entries,
    bool Active);

/// <summary>
/// Сборка и отбор предметов вкладки «Мои предметы» по записям владения игрока.
/// </summary>
public static class SponsorInventoryOwnedItems
{
    /// <summary>
    /// Один предмет на позицию каталога, даже если записей у него несколько.
    /// Истёкшие и отозванные записи пропускаются, предметы вне каталога этой сборки тоже.
    /// </summary>
    public static List<SponsorInventoryOwnedItem> Build(
        SponsorInventoryOwnership ownership,
        Func<SponsorInventoryItemInfo, string> getName)
    {
        var entriesByItem = new Dictionary<string, List<SponsorInventoryEntry>>();
        var order = new List<string>();

        foreach (var entry in ownership.Entries)
        {
            if (entry.Status != SponsorInventoryEntryStatus.Suspended && !ownership.IsEntryActive(entry))
                continue;

            if (!entriesByItem.TryGetValue(entry.ItemId, out var list))
            {
                list = new List<SponsorInventoryEntry>();
                entriesByItem.Add(entry.ItemId, list);
                order.Add(entry.ItemId);
            }

            list.Add(entry);
        }

        var result = new List<SponsorInventoryOwnedItem>(order.Count);
        foreach (var itemId in order)
        {
            if (!ownership.Catalog.TryGetItem(itemId, out var item))
                continue;

            var entries = entriesByItem[itemId];
            entries.Sort((left, right) => CompareEntries(ownership, left, right));
            result.Add(new SponsorInventoryOwnedItem(
                item,
                getName(item),
                entries,
                ownership.IsEntryActive(entries[0])));
        }

        result.Sort(CompareItems);
        return result;
    }

    /// <summary>
    /// Сколько предметов каждого вида; виды без предметов в словарь не попадают.
    /// </summary>
    public static Dictionary<SponsorInventoryItemKind, int> CountByKind(IEnumerable<SponsorInventoryOwnedItem> items)
    {
        var counts = new Dictionary<SponsorInventoryItemKind, int>();
        foreach (var owned in items)
        {
            counts[owned.Item.Kind] = counts.GetValueOrDefault(owned.Item.Kind) + 1;
        }

        return counts;
    }

    /// <summary>
    /// Отбор по виду и поиску по названию или идентификатору предмета, без учёта регистра.
    /// </summary>
    public static List<SponsorInventoryOwnedItem> Filter(
        IEnumerable<SponsorInventoryOwnedItem> items,
        SponsorInventoryItemKind? kind,
        string? search)
    {
        var query = search?.Trim() ?? string.Empty;
        var result = new List<SponsorInventoryOwnedItem>();

        foreach (var owned in items)
        {
            if (kind is { } wanted && owned.Item.Kind != wanted)
                continue;

            if (query.Length > 0 &&
                !owned.Name.Contains(query, StringComparison.OrdinalIgnoreCase) &&
                !owned.Item.Id.Contains(query, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            result.Add(owned);
        }

        return result;
    }

    private static int CompareEntries(
        SponsorInventoryOwnership ownership,
        SponsorInventoryEntry left,
        SponsorInventoryEntry right)
    {
        var comparison = ownership.IsEntryActive(right).CompareTo(ownership.IsEntryActive(left));
        if (comparison != 0)
            return comparison;

        comparison = (left.ExpiresAt ?? DateTime.MaxValue).CompareTo(right.ExpiresAt ?? DateTime.MaxValue);
        if (comparison != 0)
            return -comparison;

        return string.CompareOrdinal(left.Id, right.Id);
    }

    // От легендарных к стандартным, внутри редкости сначала действующие, затем по виду, названию и идентификатору.
    private static int CompareItems(SponsorInventoryOwnedItem left, SponsorInventoryOwnedItem right)
    {
        var comparison = ((byte)right.Item.Rarity).CompareTo((byte)left.Item.Rarity);
        if (comparison != 0)
            return comparison;

        comparison = right.Active.CompareTo(left.Active);
        if (comparison != 0)
            return comparison;

        comparison = ((byte)left.Item.Kind).CompareTo((byte)right.Item.Kind);
        if (comparison != 0)
            return comparison;

        comparison = string.Compare(left.Name, right.Name, StringComparison.CurrentCulture);
        if (comparison != 0)
            return comparison;

        return string.CompareOrdinal(left.Item.Id, right.Item.Id);
    }
}
