using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using Content.Shared._Sunrise.SponsorInventory;

namespace Content.Server._Sunrise.SponsorInventory;

/// <summary>
/// Формат хранения раскладки спонсорского инвентаря в игровой базе данных.
/// </summary>
public static class SunriseInventoryProfileJson
{
    // Имена полей в camelCase совпадают с уже сохранёнными строками, менять их нельзя.
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);

    public static string Serialize(SunriseInventoryProfile profile)
    {
        var jobs = new Dictionary<string, StoredSelection?>();
        foreach (var (jobId, selection) in profile.Jobs)
        {
            jobs[jobId] = ToStored(selection);
        }

        var stored = new StoredProfile
        {
            Global = ToStored(profile.Global),
            Jobs = jobs,
        };

        return JsonSerializer.Serialize(stored, Options);
    }

    public static bool TryDeserialize(string json, [NotNullWhen(true)] out SunriseInventoryProfile? profile)
    {
        profile = null;

        StoredProfile? stored;
        try
        {
            stored = JsonSerializer.Deserialize<StoredProfile>(json, Options);
        }
        catch (JsonException)
        {
            return false;
        }

        if (stored == null)
            return false;

        profile = new SunriseInventoryProfile
        {
            Global = FromStored(stored.Global),
        };

        foreach (var (jobId, selection) in stored.Jobs ?? new Dictionary<string, StoredSelection?>())
        {
            profile.Jobs[jobId] = FromStored(selection);
        }

        return true;
    }

    private static StoredSelection ToStored(SunriseInventorySelection selection)
    {
        var slotItems = new Dictionary<string, string?>();
        foreach (var (slot, itemId) in selection.SlotItems)
        {
            slotItems[slot] = itemId;
        }

        return new StoredSelection
        {
            SlotItems = slotItems,
            BagItems = new List<string?>(selection.BagItems),
        };
    }

    private static SunriseInventorySelection FromStored(StoredSelection? stored)
    {
        var selection = new SunriseInventorySelection();
        if (stored == null)
            return selection;

        foreach (var (slot, itemId) in stored.SlotItems ?? new Dictionary<string, string?>())
        {
            if (itemId != null)
                selection.SlotItems[slot] = itemId;
        }

        foreach (var itemId in stored.BagItems ?? new List<string?>())
        {
            if (itemId != null)
                selection.BagItems.Add(itemId);
        }

        return selection;
    }

    private sealed class StoredProfile
    {
        public StoredSelection? Global { get; set; } = new();
        public Dictionary<string, StoredSelection?>? Jobs { get; set; } = new();
    }

    private sealed class StoredSelection
    {
        public Dictionary<string, string?>? SlotItems { get; set; } = new();
        public List<string?>? BagItems { get; set; } = new();
    }
}
