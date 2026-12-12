using Content.Shared._Sunrise.GhostTheme;
using Content.Shared._Sunrise.Pets;
using Content.Shared._Sunrise.TTS;
using Content.Shared.Humanoid.Markings;
using Content.Shared.Humanoid.Prototypes;
using Content.Sunrise.Interfaces.Shared;
using Robust.Shared.Prototypes;

namespace Content.Shared._Sunrise.SponsorInventory;

/// <summary>
/// Собирает каталог спонсорского инвентаря из данных сайта с учётом прототипов этой сборки игры.
/// </summary>
public static class SunriseInventoryCatalogFactory
{
    /// <summary>
    /// Возвращает текущий каталог, если его версия совпадает с версией данных, иначе собирает новый.
    /// </summary>
    public static SponsorInventoryCatalog GetOrCreateCatalog(
        SponsorInventoryCatalog current,
        SponsorInventoryInitialData data,
        IPrototypeManager prototype,
        ISawmill sawmill)
    {
        if (current.Version == data.CatalogVersion && !ReferenceEquals(current, SponsorInventoryCatalog.Empty))
            return current;

        return CreateInventoryCatalog(data.CatalogVersion, data.Items, data.Packs, prototype, sawmill);
    }

    /// <summary>
    /// Собирает каталог, пропуская предметы без прототипа в игре и наборы с такими предметами.
    /// Пропущенное перечисляется в журнале один раз на сборку каталога.
    /// </summary>
    public static SponsorInventoryCatalog CreateInventoryCatalog(
        string version,
        IEnumerable<SponsorInventoryItemInfo> items,
        IEnumerable<SponsorInventoryPackInfo> packs,
        IPrototypeManager prototype,
        ISawmill sawmill)
    {
        var knownItems = new List<SponsorInventoryItemInfo>();
        var knownItemIds = new HashSet<string>();
        List<string>? missingItems = null;

        foreach (var item in items)
        {
            if (HasPrototype(item.Kind, item.Prototype, prototype))
            {
                knownItems.Add(item);
                knownItemIds.Add(item.Id);
                continue;
            }

            missingItems ??= new List<string>();
            missingItems.Add($"{item.Id} ({SponsorInventoryContract.ToContractString(item.Kind)}: {item.Prototype})");
        }

        var knownPacks = new List<SponsorInventoryPackInfo>();
        List<string>? skippedPacks = null;

        foreach (var pack in packs)
        {
            if (IsPackComplete(pack, knownItemIds))
            {
                knownPacks.Add(pack);
                continue;
            }

            skippedPacks ??= new List<string>();
            skippedPacks.Add(pack.Id);
        }

        if (missingItems != null)
        {
            sawmill.Warning(
                $"Sponsor inventory catalog {version}: skipped {missingItems.Count} items without game prototypes: {string.Join(", ", missingItems)}");
        }

        if (skippedPacks != null)
        {
            sawmill.Warning(
                $"Sponsor inventory catalog {version}: skipped {skippedPacks.Count} packs with unknown items: {string.Join(", ", skippedPacks)}");
        }

        return new SponsorInventoryCatalog(version, knownItems, knownPacks);
    }

    /// <summary>
    /// Есть ли в игре прототип, на который ссылается предмет каталога указанного вида.
    /// </summary>
    public static bool HasPrototype(SponsorInventoryItemKind kind, string prototypeId, IPrototypeManager prototype)
    {
        if (string.IsNullOrWhiteSpace(prototypeId))
            return false;

        return kind switch
        {
            SponsorInventoryItemKind.Equipment => prototype.HasIndex<EntityPrototype>(prototypeId),
            SponsorInventoryItemKind.Species => prototype.HasIndex<SpeciesPrototype>(prototypeId),
            SponsorInventoryItemKind.Marking => prototype.HasIndex<MarkingPrototype>(prototypeId),
            SponsorInventoryItemKind.Voice => prototype.HasIndex<TTSVoicePrototype>(prototypeId),
            SponsorInventoryItemKind.GhostTheme => prototype.HasIndex<GhostThemePrototype>(prototypeId),
            SponsorInventoryItemKind.Pet => prototype.HasIndex<PetSelectionPrototype>(prototypeId),
            _ => false,
        };
    }

    private static bool IsPackComplete(SponsorInventoryPackInfo pack, HashSet<string> knownItemIds)
    {
        if (pack.ItemIds.Length == 0)
            return false;

        foreach (var itemId in pack.ItemIds)
        {
            if (!knownItemIds.Contains(itemId))
                return false;
        }

        return true;
    }
}
