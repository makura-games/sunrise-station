using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using Content.Sunrise.Interfaces.Shared;

namespace Content.Server._Sunrise.SponsorInventory;

/// <summary>
/// Разбор тел ответов API спонсорского инвентаря без привязки к HTTP.
/// Незнакомое значение перечисления или битый элемент не роняют весь ответ: элемент пропускается с записью в журнал.
/// </summary>
public static class SponsorInventoryContractParser
{
    public const int MaxIdLength = 128;
    public const int MaxTextLength = 4096;
    public const int MaxUsageEntries = 128;
    public const int MaxPackPrice = 2_000_000_000;

    /// <summary>
    /// Разбирает ответ с каталогом и записями владения. false означает, что ответ непригоден целиком.
    /// </summary>
    public static bool TryParseInitialData(
        string json,
        [NotNullWhen(true)] out SponsorInventoryInitialData? data,
        Action<string>? warn = null)
    {
        data = null;

        try
        {
            using var document = JsonDocument.Parse(json);
            return TryParseInitialData(document.RootElement, out data, warn);
        }
        catch (JsonException e)
        {
            warn?.Invoke($"Sponsor inventory initial data is not valid JSON: {e.Message}");
            return false;
        }
    }

    /// <summary>
    /// Разбирает уже прочитанный корень ответа с каталогом и записями владения.
    /// </summary>
    public static bool TryParseInitialData(
        JsonElement root,
        [NotNullWhen(true)] out SponsorInventoryInitialData? data,
        Action<string>? warn = null)
    {
        data = null;

        if (root.ValueKind != JsonValueKind.Object ||
            !TryGetString(root, "catalogVersion", out var catalogVersion) || string.IsNullOrWhiteSpace(catalogVersion) ||
            !TryGetString(root, "revision", out var revision) || revision == null ||
            !TryGetInt(root, "sponsorTier", out var sponsorTier) || sponsorTier < 0 ||
            !TryGetInt(root, "balance", out var balance) || balance < 0 ||
            !root.TryGetProperty("items", out var itemsElement) || itemsElement.ValueKind != JsonValueKind.Array ||
            !root.TryGetProperty("entries", out var entriesElement) || entriesElement.ValueKind != JsonValueKind.Array)
        {
            warn?.Invoke("Sponsor inventory initial data has no valid catalogVersion, revision, sponsorTier, balance, items or entries");
            return false;
        }

        var items = ParseItems(itemsElement, warn);

        var packs = new List<SponsorInventoryPackInfo>();
        if (root.TryGetProperty("packs", out var packsElement) && packsElement.ValueKind != JsonValueKind.Null)
        {
            if (packsElement.ValueKind != JsonValueKind.Array)
            {
                warn?.Invoke("Sponsor inventory initial data has malformed packs");
                return false;
            }

            packs = ParsePacks(packsElement, items, warn);
        }

        data = new SponsorInventoryInitialData
        {
            CatalogVersion = catalogVersion,
            Items = items.ToArray(),
            Packs = packs.ToArray(),
            Entries = ParseEntries(entriesElement, warn).ToArray(),
            SponsorTier = sponsorTier,
            Balance = balance,
            Revision = revision,
        };
        return true;
    }

    /// <summary>
    /// Разбирает ответ на покупку. false означает, что исход по этому ответу определить нельзя.
    /// </summary>
    public static bool TryParsePurchaseResult(
        string json,
        [NotNullWhen(true)] out SponsorInventoryPurchaseResult? result,
        Action<string>? warn = null)
    {
        result = null;

        try
        {
            using var document = JsonDocument.Parse(json);
            return TryParsePurchaseResult(document.RootElement, out result, warn);
        }
        catch (JsonException e)
        {
            warn?.Invoke($"Sponsor inventory purchase result is not valid JSON: {e.Message}");
            return false;
        }
    }

    /// <summary>
    /// Разбирает уже прочитанный корень ответа на покупку.
    /// </summary>
    public static bool TryParsePurchaseResult(
        JsonElement root,
        [NotNullWhen(true)] out SponsorInventoryPurchaseResult? result,
        Action<string>? warn = null)
    {
        result = null;

        if (root.ValueKind != JsonValueKind.Object ||
            !root.TryGetProperty("success", out var successElement) ||
            successElement.ValueKind is not (JsonValueKind.True or JsonValueKind.False) ||
            !TryGetString(root, "operationId", out var operationId) ||
            !TryGetString(root, "revision", out var revision) ||
            !TryGetNullableInt(root, "balance", out var balance) || balance < 0)
        {
            warn?.Invoke("Sponsor inventory purchase result has no valid success, operationId, revision or balance");
            return false;
        }

        var success = successElement.ValueKind == JsonValueKind.True;
        var entries = new List<SponsorInventoryEntry>();
        if (root.TryGetProperty("entries", out var entriesElement) && entriesElement.ValueKind != JsonValueKind.Null)
        {
            if (entriesElement.ValueKind != JsonValueKind.Array)
            {
                warn?.Invoke("Sponsor inventory purchase result has malformed entries");
                return false;
            }

            entries = ParseEntries(entriesElement, warn);
        }

        var error = SponsorInventoryPurchaseError.None;
        if (!success)
        {
            if (!TryGetString(root, "error", out var errorCode) ||
                !SponsorInventoryContract.TryParsePurchaseError(errorCode, out error))
            {
                // Сырой код остаётся только в журнале: игроку показывается локализованное «неизвестная ошибка».
                warn?.Invoke($"Sponsor inventory purchase failed with unknown error code '{errorCode}'");
                error = SponsorInventoryPurchaseError.Unknown;
            }
        }

        result = new SponsorInventoryPurchaseResult
        {
            Success = success,
            Entries = success ? entries.ToArray() : Array.Empty<SponsorInventoryEntry>(),
            OperationId = operationId,
            Balance = balance,
            Revision = revision,
            Error = error,
        };
        return true;
    }

    /// <summary>
    /// Допустим ли идентификатор предмета, набора или записи: непустой, ограниченной длины, из безопасных символов.
    /// </summary>
    public static bool IsReasonableId([NotNullWhen(true)] string? id)
    {
        if (string.IsNullOrEmpty(id) || id.Length > MaxIdLength)
            return false;

        foreach (var c in id)
        {
            if (!char.IsAsciiLetterOrDigit(c) && c is not ('_' or '.' or ':' or '-'))
                return false;
        }

        return true;
    }

    private static List<SponsorInventoryItemInfo> ParseItems(JsonElement array, Action<string>? warn)
    {
        var items = new List<SponsorInventoryItemInfo>();
        var ids = new HashSet<string>();
        var prototypes = new HashSet<(SponsorInventoryItemKind, string)>();

        foreach (var element in array.EnumerateArray())
        {
            if (!TryParseItem(element, out var item, out var reason))
            {
                warn?.Invoke($"Skipped sponsor inventory item {DescribeId(element)}: {reason}");
                continue;
            }

            if (ids.Contains(item.Id))
            {
                warn?.Invoke($"Skipped sponsor inventory item {item.Id}: duplicate id");
                continue;
            }

            if (!prototypes.Add((item.Kind, item.Prototype)))
            {
                warn?.Invoke($"Skipped sponsor inventory item {item.Id}: prototype {item.Prototype} is already used by another item of the same kind");
                continue;
            }

            ids.Add(item.Id);
            items.Add(item);
        }

        return items;
    }

    private static bool TryParseItem(
        JsonElement element,
        [NotNullWhen(true)] out SponsorInventoryItemInfo? item,
        out string reason)
    {
        item = null;

        if (element.ValueKind != JsonValueKind.Object)
        {
            reason = "not an object";
            return false;
        }

        if (!TryGetString(element, "id", out var id) || !IsReasonableId(id))
        {
            reason = "invalid id";
            return false;
        }

        if (!TryGetString(element, "kind", out var kindValue) ||
            !SponsorInventoryContract.TryParseKind(kindValue, out var kind))
        {
            reason = $"unknown kind '{kindValue}'";
            return false;
        }

        if (!TryGetString(element, "prototype", out var prototype) ||
            string.IsNullOrWhiteSpace(prototype) ||
            prototype.Length > MaxIdLength)
        {
            reason = "invalid prototype";
            return false;
        }

        if (!TryGetString(element, "rarity", out var rarityValue) ||
            !SponsorInventoryContract.TryParseRarity(rarityValue, out var rarity))
        {
            reason = $"unknown rarity '{rarityValue}'";
            return false;
        }

        if (!TryGetText(element, "name", out var name) ||
            !TryGetText(element, "description", out var description))
        {
            reason = "invalid name or description";
            return false;
        }

        if (!TryGetBool(element, "network", out var network) ||
            !TryGetBool(element, "purchasable", out var purchasable) ||
            !TryGetInt(element, "price", out var price) ||
            price < 0)
        {
            reason = "invalid network, purchasable or price";
            return false;
        }

        if (!TryParseUsage(element, out var usage))
        {
            reason = "invalid usage";
            return false;
        }

        if (!TryGetIntArray(element, "includedInTiers", out var includedInTiers))
        {
            reason = "invalid includedInTiers";
            return false;
        }

        item = new SponsorInventoryItemInfo
        {
            Id = id,
            Kind = kind,
            Prototype = prototype,
            Rarity = rarity,
            Network = network,
            Name = name,
            Description = description,
            Usage = usage,
            Purchasable = purchasable,
            Price = price,
            IncludedInTiers = includedInTiers,
        };
        reason = string.Empty;
        return true;
    }

    private static bool TryParseUsage(JsonElement item, [NotNullWhen(true)] out SponsorInventoryUsageInfo? usage)
    {
        usage = new SponsorInventoryUsageInfo();

        if (!item.TryGetProperty("usage", out var element) || element.ValueKind == JsonValueKind.Null)
            return true;

        if (element.ValueKind != JsonValueKind.Object ||
            !TryGetIdArray(element, "jobs", MaxUsageEntries, out var jobs) ||
            !TryGetIdArray(element, "departments", MaxUsageEntries, out var departments) ||
            !TryGetIdArray(element, "excludeJobs", MaxUsageEntries, out var excludeJobs))
        {
            return false;
        }

        usage.Jobs = jobs;
        usage.Departments = departments;
        usage.ExcludeJobs = excludeJobs;
        return true;
    }

    private static List<SponsorInventoryPackInfo> ParsePacks(
        JsonElement array,
        List<SponsorInventoryItemInfo> items,
        Action<string>? warn)
    {
        var itemIds = new HashSet<string>();
        foreach (var item in items)
        {
            itemIds.Add(item.Id);
        }

        var packs = new List<SponsorInventoryPackInfo>();
        var ids = new HashSet<string>();

        foreach (var element in array.EnumerateArray())
        {
            if (!TryParsePack(element, itemIds, out var pack, out var reason))
            {
                warn?.Invoke($"Skipped sponsor inventory pack {DescribeId(element)}: {reason}");
                continue;
            }

            if (!ids.Add(pack.Id))
            {
                warn?.Invoke($"Skipped sponsor inventory pack {pack.Id}: duplicate id");
                continue;
            }

            packs.Add(pack);
        }

        return packs;
    }

    private static bool TryParsePack(
        JsonElement element,
        HashSet<string> itemIds,
        [NotNullWhen(true)] out SponsorInventoryPackInfo? pack,
        out string reason)
    {
        pack = null;

        if (element.ValueKind != JsonValueKind.Object)
        {
            reason = "not an object";
            return false;
        }

        if (!TryGetString(element, "id", out var id) || !IsReasonableId(id))
        {
            reason = "invalid id";
            return false;
        }

        if (!TryGetText(element, "name", out var name) ||
            !TryGetText(element, "description", out var description))
        {
            reason = "invalid name or description";
            return false;
        }

        if (!TryGetInt(element, "price", out var price) || price is < 0 or > MaxPackPrice)
        {
            reason = "invalid price";
            return false;
        }

        if (!TryGetIdArray(element, "itemIds", int.MaxValue, out var packItemIds) || packItemIds.Length == 0)
        {
            reason = "invalid itemIds";
            return false;
        }

        var uniqueItemIds = new HashSet<string>();
        foreach (var itemId in packItemIds)
        {
            // Набор с предметом, которого игра не знает, нельзя продавать: игрок получит не всё оплаченное.
            if (!itemIds.Contains(itemId))
            {
                reason = $"unknown item '{itemId}'";
                return false;
            }

            if (!uniqueItemIds.Add(itemId))
            {
                reason = $"duplicate item '{itemId}'";
                return false;
            }
        }

        if (!TryGetString(element, "previewItemId", out var previewItemId) ||
            previewItemId != null && !itemIds.Contains(previewItemId))
        {
            reason = "invalid previewItemId";
            return false;
        }

        pack = new SponsorInventoryPackInfo
        {
            Id = id,
            Name = name,
            Description = description,
            PreviewItemId = previewItemId,
            ItemIds = packItemIds,
            Price = price,
        };
        reason = string.Empty;
        return true;
    }

    private static List<SponsorInventoryEntry> ParseEntries(JsonElement array, Action<string>? warn)
    {
        var entries = new List<SponsorInventoryEntry>();
        var ids = new HashSet<string>();

        foreach (var element in array.EnumerateArray())
        {
            if (!TryParseEntry(element, out var entry, out var reason))
            {
                warn?.Invoke($"Skipped sponsor inventory entry {DescribeId(element)}: {reason}");
                continue;
            }

            if (!ids.Add(entry.Id))
            {
                warn?.Invoke($"Skipped sponsor inventory entry {entry.Id}: duplicate id");
                continue;
            }

            entries.Add(entry);
        }

        return entries;
    }

    private static bool TryParseEntry(
        JsonElement element,
        [NotNullWhen(true)] out SponsorInventoryEntry? entry,
        out string reason)
    {
        entry = null;

        if (element.ValueKind != JsonValueKind.Object)
        {
            reason = "not an object";
            return false;
        }

        if (!TryGetString(element, "id", out var id) || !IsReasonableId(id))
        {
            reason = "invalid id";
            return false;
        }

        if (!TryGetString(element, "itemId", out var itemId) || !IsReasonableId(itemId))
        {
            reason = "invalid itemId";
            return false;
        }

        if (!TryGetString(element, "source", out var sourceValue) ||
            !SponsorInventoryContract.TryParseSource(sourceValue, out var source))
        {
            reason = $"unknown source '{sourceValue}'";
            return false;
        }

        if (!TryGetString(element, "ownershipType", out var ownershipValue) ||
            !SponsorInventoryContract.TryParseOwnershipType(ownershipValue, out var ownershipType))
        {
            reason = $"unknown ownershipType '{ownershipValue}'";
            return false;
        }

        if (!TryGetString(element, "status", out var statusValue) ||
            !SponsorInventoryContract.TryParseStatus(statusValue, out var status))
        {
            reason = $"unknown status '{statusValue}'";
            return false;
        }

        if (!TryGetString(element, "scope", out var scopeValue) ||
            !SponsorInventoryContract.TryParseScope(scopeValue, out var scope))
        {
            reason = $"unknown scope '{scopeValue}'";
            return false;
        }

        if (!TryGetUtcDateTime(element, "expiresAt", out var expiresAt))
        {
            reason = "invalid expiresAt";
            return false;
        }

        if (!TryGetUtcDateTime(element, "grantedAt", out var grantedAt) || grantedAt == null)
        {
            reason = "invalid grantedAt";
            return false;
        }

        if (!TryGetText(element, "grantCode", out var grantCode))
        {
            reason = "invalid grantCode";
            return false;
        }

        entry = new SponsorInventoryEntry
        {
            Id = id,
            ItemId = itemId,
            Source = source,
            OwnershipType = ownershipType,
            Status = status,
            Scope = scope,
            ExpiresAt = expiresAt,
            GrantCode = grantCode,
            GrantedAt = grantedAt.Value,
        };
        reason = string.Empty;
        return true;
    }

    private static string DescribeId(JsonElement element)
    {
        if (element.ValueKind == JsonValueKind.Object && TryGetString(element, "id", out var id) && IsReasonableId(id))
            return id;

        return "<no id>";
    }

    /// <summary>
    /// Читает строковое поле. Отсутствующее поле и null дают null; false только при значении другого типа.
    /// </summary>
    private static bool TryGetString(JsonElement obj, string name, out string? value)
    {
        value = null;

        if (!obj.TryGetProperty(name, out var element) || element.ValueKind == JsonValueKind.Null)
            return true;

        if (element.ValueKind != JsonValueKind.String)
            return false;

        value = element.GetString();
        return true;
    }

    private static bool TryGetText(JsonElement obj, string name, out string? value)
    {
        return TryGetString(obj, name, out value) && (value == null || value.Length <= MaxTextLength);
    }

    private static bool TryGetBool(JsonElement obj, string name, out bool value)
    {
        value = false;

        if (!obj.TryGetProperty(name, out var element) || element.ValueKind == JsonValueKind.Null)
            return true;

        if (element.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
            return false;

        value = element.ValueKind == JsonValueKind.True;
        return true;
    }

    private static bool TryGetInt(JsonElement obj, string name, out int value)
    {
        if (!TryGetNullableInt(obj, name, out var nullable))
        {
            value = 0;
            return false;
        }

        value = nullable ?? 0;
        return true;
    }

    private static bool TryGetNullableInt(JsonElement obj, string name, out int? value)
    {
        value = null;

        if (!obj.TryGetProperty(name, out var element) || element.ValueKind == JsonValueKind.Null)
            return true;

        if (element.ValueKind != JsonValueKind.Number || !element.TryGetInt32(out var number))
            return false;

        value = number;
        return true;
    }

    private static bool TryGetIntArray(JsonElement obj, string name, out int[] values)
    {
        values = [];

        if (!obj.TryGetProperty(name, out var element) || element.ValueKind == JsonValueKind.Null)
            return true;

        if (element.ValueKind != JsonValueKind.Array)
            return false;

        var list = new List<int>();
        foreach (var entry in element.EnumerateArray())
        {
            if (entry.ValueKind != JsonValueKind.Number || !entry.TryGetInt32(out var number))
                return false;

            list.Add(number);
        }

        values = list.ToArray();
        return true;
    }

    private static bool TryGetIdArray(JsonElement obj, string name, int maxCount, out string[] values)
    {
        values = [];

        if (!obj.TryGetProperty(name, out var element) || element.ValueKind == JsonValueKind.Null)
            return true;

        if (element.ValueKind != JsonValueKind.Array)
            return false;

        var list = new List<string>();
        foreach (var entry in element.EnumerateArray())
        {
            if (entry.ValueKind != JsonValueKind.String || list.Count >= maxCount)
                return false;

            var value = entry.GetString();
            if (string.IsNullOrWhiteSpace(value) || value.Length > MaxIdLength)
                return false;

            list.Add(value);
        }

        values = list.ToArray();
        return true;
    }

    private static bool TryGetUtcDateTime(JsonElement obj, string name, out DateTime? value)
    {
        value = null;

        if (!obj.TryGetProperty(name, out var element) || element.ValueKind == JsonValueKind.Null)
            return true;

        if (element.ValueKind != JsonValueKind.String || !element.TryGetDateTimeOffset(out var parsed))
            return false;

        value = parsed.UtcDateTime;
        return true;
    }
}
