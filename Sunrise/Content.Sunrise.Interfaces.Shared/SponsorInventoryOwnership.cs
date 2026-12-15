namespace Content.Sunrise.Interfaces.Shared;

/// <summary>
/// Неизменяемый снимок владения игрока: каталог и записи владения.
/// Срок записей сверяется с часами сервера в момент каждого запроса, поэтому ответы нельзя кэшировать.
/// </summary>
public sealed class SponsorInventoryOwnership
{
    private readonly Dictionary<string, SponsorInventoryEntry[]> _entriesByItem = new();
    private readonly SponsorInventoryEntry[] _entries;
    private readonly Func<DateTime> _utcNow;

    public SponsorInventoryCatalog Catalog { get; }

    /// <summary>
    /// Все записи владения, включая приостановленные и истёкшие: нужны для отображения.
    /// </summary>
    public IReadOnlyList<SponsorInventoryEntry> Entries => _entries;

    /// <summary>
    /// Текущее время сервера в UTC по часам этого снимка.
    /// </summary>
    public DateTime UtcNow => _utcNow();

    /// <param name="catalog">Каталог, к предметам которого относятся записи.</param>
    /// <param name="entries">Записи владения; при повторе идентификатора остаётся последняя.</param>
    /// <param name="utcNow">Часы сервера в UTC. Клиент передаёт синхронизированное время сервера.</param>
    public SponsorInventoryOwnership(
        SponsorInventoryCatalog catalog,
        IEnumerable<SponsorInventoryEntry> entries,
        Func<DateTime>? utcNow = null)
    {
        Catalog = catalog;
        _utcNow = utcNow ?? (static () => DateTime.UtcNow);

        var byId = new Dictionary<string, int>();
        var entryList = new List<SponsorInventoryEntry>();
        foreach (var entry in entries)
        {
            if (byId.TryGetValue(entry.Id, out var index))
            {
                entryList[index] = entry;
                continue;
            }

            byId.Add(entry.Id, entryList.Count);
            entryList.Add(entry);
        }

        _entries = entryList.ToArray();

        var grouped = new Dictionary<string, List<SponsorInventoryEntry>>();
        foreach (var entry in _entries)
        {
            if (!grouped.TryGetValue(entry.ItemId, out var list))
            {
                list = new List<SponsorInventoryEntry>();
                grouped.Add(entry.ItemId, list);
            }

            list.Add(entry);
        }

        foreach (var (itemId, list) in grouped)
        {
            _entriesByItem.Add(itemId, list.ToArray());
        }
    }

    /// <summary>
    /// Действует ли запись сейчас: статус «активна» и срок не истёк.
    /// </summary>
    public bool IsEntryActive(SponsorInventoryEntry entry)
    {
        return IsEntryActive(entry, _utcNow());
    }

    /// <summary>
    /// Доступен ли предмет каталога: есть хотя бы одна действующая запись.
    /// </summary>
    public bool IsItemAvailable(string? itemId)
    {
        if (!Catalog.TryGetItem(itemId, out var item))
            return false;

        return HasActiveEntry(item.Id, permanentOnly: false);
    }

    /// <summary>
    /// Доступен ли прототип указанного вида через предмет каталога.
    /// </summary>
    public bool IsPrototypeAvailable(SponsorInventoryItemKind kind, string? prototype)
    {
        return Catalog.TryGetItem(kind, prototype, out var item) && HasActiveEntry(item.Id, permanentOnly: false);
    }

    /// <summary>
    /// Есть ли у предмета действующая бессрочная запись: такой предмет повторно не покупается.
    /// </summary>
    public bool IsOwnedPermanently(string? itemId)
    {
        return itemId != null && HasActiveEntry(itemId, permanentOnly: true);
    }

    /// <summary>
    /// Возвращает все записи предмета, включая недействующие.
    /// </summary>
    public IReadOnlyList<SponsorInventoryEntry> GetEntries(string? itemId)
    {
        if (itemId != null && _entriesByItem.TryGetValue(itemId, out var entries))
            return entries;

        return Array.Empty<SponsorInventoryEntry>();
    }

    /// <summary>
    /// Возвращает прототипы указанного вида, доступные игроку сейчас.
    /// </summary>
    public List<string> GetAvailablePrototypes(SponsorInventoryItemKind kind)
    {
        var result = new List<string>();
        AddAvailablePrototypes(kind, result);
        return result;
    }

    /// <summary>
    /// Дописывает в коллекцию прототипы указанного вида, доступные игроку сейчас.
    /// </summary>
    public void AddAvailablePrototypes(SponsorInventoryItemKind kind, ICollection<string> target)
    {
        var now = _utcNow();
        foreach (var (itemId, entries) in _entriesByItem)
        {
            if (!Catalog.TryGetItem(itemId, out var item) || item.Kind != kind)
                continue;

            foreach (var entry in entries)
            {
                if (!IsEntryActive(entry, now))
                    continue;

                target.Add(item.Prototype);
                break;
            }
        }
    }

    /// <summary>
    /// Возвращает новый снимок с добавленными записями; запись с уже известным идентификатором заменяется.
    /// </summary>
    public SponsorInventoryOwnership WithEntries(IEnumerable<SponsorInventoryEntry> entries)
    {
        var merged = new List<SponsorInventoryEntry>(_entries);
        merged.AddRange(entries);
        return new SponsorInventoryOwnership(Catalog, merged, _utcNow);
    }

    /// <summary>
    /// Возвращает тот же набор записей поверх другого каталога.
    /// </summary>
    public SponsorInventoryOwnership WithCatalog(SponsorInventoryCatalog catalog)
    {
        return new SponsorInventoryOwnership(catalog, _entries, _utcNow);
    }

    /// <summary>
    /// Возвращает копию записей для отправки по сети.
    /// </summary>
    public SponsorInventoryEntry[] GetEntriesArray()
    {
        return (SponsorInventoryEntry[]) _entries.Clone();
    }

    private bool HasActiveEntry(string itemId, bool permanentOnly)
    {
        if (!_entriesByItem.TryGetValue(itemId, out var entries))
            return false;

        var now = _utcNow();
        foreach (var entry in entries)
        {
            if (permanentOnly && entry.OwnershipType != SponsorInventoryOwnershipType.Permanent)
                continue;

            if (IsEntryActive(entry, now))
                return true;
        }

        return false;
    }

    private static bool IsEntryActive(SponsorInventoryEntry entry, DateTime utcNow)
    {
        return entry.Status == SponsorInventoryEntryStatus.Active &&
               (entry.ExpiresAt is not { } expiresAt || expiresAt > utcNow);
    }
}
