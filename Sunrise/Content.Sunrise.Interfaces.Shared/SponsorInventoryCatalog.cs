using System.Diagnostics.CodeAnalysis;

namespace Content.Sunrise.Interfaces.Shared;

/// <summary>
/// Неизменяемый каталог спонсорского инвентаря с индексами поиска.
/// Собирается один раз на версию каталога и переиспользуется всеми проверками.
/// </summary>
public sealed class SponsorInventoryCatalog
{
    public static readonly SponsorInventoryCatalog Empty = new(string.Empty, [], []);

    private readonly Dictionary<string, SponsorInventoryItemInfo> _itemsById = new();
    private readonly Dictionary<PrototypeKey, SponsorInventoryItemInfo> _itemsByPrototype = new();
    private readonly Dictionary<string, SponsorInventoryPackInfo> _packsById = new();
    private readonly SponsorInventoryItemInfo[] _items;
    private readonly SponsorInventoryPackInfo[] _packs;

    public string Version { get; }

    public IReadOnlyList<SponsorInventoryItemInfo> Items => _items;

    public IReadOnlyList<SponsorInventoryPackInfo> Packs => _packs;

    /// <summary>
    /// При повторе идентификатора или пары «вид + прототип» остаётся первый элемент.
    /// </summary>
    public SponsorInventoryCatalog(
        string version,
        IEnumerable<SponsorInventoryItemInfo> items,
        IEnumerable<SponsorInventoryPackInfo> packs)
    {
        Version = version;

        var itemList = new List<SponsorInventoryItemInfo>();
        foreach (var item in items)
        {
            var key = new PrototypeKey(item.Kind, item.Prototype);
            if (_itemsById.ContainsKey(item.Id) || _itemsByPrototype.ContainsKey(key))
                continue;

            _itemsById.Add(item.Id, item);
            _itemsByPrototype.Add(key, item);
            itemList.Add(item);
        }

        var packList = new List<SponsorInventoryPackInfo>();
        foreach (var pack in packs)
        {
            if (_packsById.TryAdd(pack.Id, pack))
                packList.Add(pack);
        }

        _items = itemList.ToArray();
        _packs = packList.ToArray();
    }

    public bool TryGetItem(string? itemId, [NotNullWhen(true)] out SponsorInventoryItemInfo? item)
    {
        item = null;
        return itemId != null && _itemsById.TryGetValue(itemId, out item);
    }

    public bool TryGetItem(
        SponsorInventoryItemKind kind,
        string? prototype,
        [NotNullWhen(true)] out SponsorInventoryItemInfo? item)
    {
        item = null;
        return prototype != null && _itemsByPrototype.TryGetValue(new PrototypeKey(kind, prototype), out item);
    }

    /// <summary>
    /// Ищет предмет экипировки по прототипу сущности.
    /// </summary>
    public bool TryGetEquipment(string? entityPrototype, [NotNullWhen(true)] out SponsorInventoryItemInfo? item)
    {
        return TryGetItem(SponsorInventoryItemKind.Equipment, entityPrototype, out item);
    }

    public bool TryGetPack(string? packId, [NotNullWhen(true)] out SponsorInventoryPackInfo? pack)
    {
        pack = null;
        return packId != null && _packsById.TryGetValue(packId, out pack);
    }

    /// <summary>
    /// Возвращает копии массивов каталога для отправки по сети.
    /// </summary>
    public SponsorInventoryItemInfo[] GetItemsArray()
    {
        return (SponsorInventoryItemInfo[])_items.Clone();
    }

    /// <inheritdoc cref="GetItemsArray"/>
    public SponsorInventoryPackInfo[] GetPacksArray()
    {
        return (SponsorInventoryPackInfo[])_packs.Clone();
    }

    private readonly record struct PrototypeKey(SponsorInventoryItemKind Kind, string Prototype);
}
