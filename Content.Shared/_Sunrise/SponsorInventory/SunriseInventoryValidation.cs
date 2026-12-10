using System.Linq;
using Content.Shared.Preferences.Loadouts;
using Content.Shared.Roles;
using Content.Sunrise.Interfaces.Shared;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;

namespace Content.Shared._Sunrise.SponsorInventory;

/// <summary>
/// Shared validation for sponsor inventory profile data received from clients.
/// </summary>
public static class SunriseInventoryValidation
{
    private const int MaxJobSelectionCount = 128;
    private const int MaxSlotSelectionCount = 64;
    private const int MaxBagSelectionCount = 128;
    private const int MaxPrototypeIdLength = 128;
    private const int MaxSlotIdLength = 64;

    /// <summary>
    /// Нормализует раскладку по снимку владения: предметы без действующей записи и чужие профессии отбрасываются.
    /// </summary>
    public static SunriseInventoryProfile EnsureValid(
        SunriseInventoryProfile profile,
        IPrototypeManager prototype,
        SponsorInventoryOwnership ownership)
    {
        if (ownership.Catalog.Items.Count == 0)
            return new SunriseInventoryProfile();

        var valid = new SunriseInventoryProfile
        {
            Global = EnsureValidSelection(profile.Global, null, ownership, prototype),
        };

        var checkedJobs = 0;
        foreach (var (jobId, selection) in profile.Jobs)
        {
            if (++checkedJobs > MaxJobSelectionCount)
                break;

            if (!IsReasonableId(jobId, MaxPrototypeIdLength) || !prototype.HasIndex<JobPrototype>(jobId))
                continue;

            var validSelection = EnsureValidSelection(selection, jobId, ownership, prototype);

            if (!validSelection.IsEmpty())
                valid.Jobs[jobId] = validSelection;
        }

        return valid;
    }

    /// <summary>
    /// Может ли игрок использовать предмет каталога при выбранной профессией.
    /// </summary>
    public static bool CanUseItem(
        string inventoryItemId,
        string? jobId,
        IPrototypeManager prototype,
        SponsorInventoryOwnership ownership)
    {
        return IsReasonableId(inventoryItemId, MaxPrototypeIdLength) &&
               ownership.Catalog.TryGetItem(inventoryItemId, out var item) &&
               CanUseItem(item, jobId, ownership, prototype);
    }

    /// <summary>
    /// Проверяет обычный loadout на наличие предметов каталога, которыми игрок не владеет.
    /// </summary>
    public static bool CanUseLoadout(
        LoadoutPrototype loadout,
        IPrototypeManager prototype,
        SponsorInventoryOwnership ownership)
    {
        return CanUseLoadout(loadout, prototype, ownership.Catalog, ownership);
    }

    /// <summary>
    /// Проверяет обычный loadout для игрока. Пока владение неизвестно, предметы каталога считаются недоступными.
    /// </summary>
    public static bool CanUseLoadout(
        LoadoutPrototype loadout,
        IPrototypeManager prototype,
        ISponsorInventoryManager inventory,
        NetUserId userId)
    {
        inventory.TryGetOwnership(userId, out var ownership);
        return CanUseLoadout(loadout, prototype, ownership?.Catalog ?? inventory.Catalog, ownership);
    }

    /// <summary>
    /// Добавляет прототипы предметов каталога из loadout, недоступные игроку. Пока владение неизвестно, недоступны все.
    /// </summary>
    public static void AddUnavailableLoadoutPrototypes(
        LoadoutPrototype loadout,
        IPrototypeManager prototype,
        ISponsorInventoryManager inventory,
        NetUserId userId,
        ISet<string> target)
    {
        inventory.TryGetOwnership(userId, out var ownership);
        var catalog = ownership?.Catalog ?? inventory.Catalog;
        foreach (var entityPrototype in GetLoadoutEntityPrototypes(loadout, prototype))
        {
            if (catalog.TryGetEquipment(entityPrototype, out var item) &&
                (ownership == null || !ownership.IsItemAvailable(item.Id)))
            {
                target.Add(entityPrototype);
            }
        }
    }

    private static bool CanUseLoadout(
        LoadoutPrototype loadout,
        IPrototypeManager prototype,
        SponsorInventoryCatalog catalog,
        SponsorInventoryOwnership? ownership)
    {
        if (catalog.Items.Count == 0)
            return true;

        foreach (var entityPrototype in GetLoadoutEntityPrototypes(loadout, prototype))
        {
            if (!catalog.TryGetEquipment(entityPrototype, out var item))
                continue;

            if (ownership == null || !ownership.IsItemAvailable(item.Id))
                return false;
        }

        return true;
    }

    /// <summary>
    /// Merges global sponsor inventory choices with job-specific overrides.
    /// </summary>
    public static SunriseInventorySelection GetEffectiveSelection(SunriseInventoryProfile profile, string? jobId)
    {
        var selection = new SunriseInventorySelection();
        CopySelectionLayer(profile.Global, selection);

        if (jobId == null || !profile.Jobs.TryGetValue(jobId, out var jobSelection))
            return selection;

        CopySelectionLayer(jobSelection, selection);
        return selection;
    }

    private static SunriseInventorySelection EnsureValidSelection(
        SunriseInventorySelection selection,
        string? jobId,
        SponsorInventoryOwnership ownership,
        IPrototypeManager prototype)
    {
        var valid = new SunriseInventorySelection();
        var usedItems = new HashSet<string>();

        var checkedSlotItems = 0;
        foreach (var (slot, itemId) in selection.SlotItems)
        {
            if (++checkedSlotItems > MaxSlotSelectionCount)
                break;

            if (!IsReasonableId(slot, MaxSlotIdLength) ||
                !IsReasonableId(itemId, MaxPrototypeIdLength) ||
                usedItems.Contains(itemId) ||
                !ownership.Catalog.TryGetItem(itemId, out var item) ||
                !CanUseItem(item, jobId, ownership, prototype))
            {
                continue;
            }

            valid.SlotItems[slot] = itemId;
            usedItems.Add(itemId);
        }

        var checkedBagItems = 0;
        foreach (var itemId in selection.BagItems)
        {
            if (++checkedBagItems > MaxBagSelectionCount)
                break;

            if (!IsReasonableId(itemId, MaxPrototypeIdLength) ||
                usedItems.Contains(itemId) ||
                !ownership.Catalog.TryGetItem(itemId, out var item) ||
                !CanUseItem(item, jobId, ownership, prototype))
            {
                continue;
            }

            valid.BagItems.Add(itemId);
            usedItems.Add(itemId);
        }

        return valid;
    }

    private static void CopySelectionLayer(SunriseInventorySelection source, SunriseInventorySelection target)
    {
        var checkedSlotItems = 0;
        foreach (var (slot, itemId) in source.SlotItems)
        {
            if (++checkedSlotItems > MaxSlotSelectionCount)
                break;

            if (!IsReasonableId(slot, MaxSlotIdLength) ||
                !IsReasonableId(itemId, MaxPrototypeIdLength) ||
                target.SlotItems.Count >= MaxSlotSelectionCount && !target.SlotItems.ContainsKey(slot))
            {
                continue;
            }

            target.SlotItems[slot] = itemId;
        }

        var checkedBagItems = 0;
        foreach (var itemId in source.BagItems)
        {
            if (++checkedBagItems > MaxBagSelectionCount ||
                target.BagItems.Count >= MaxBagSelectionCount)
            {
                break;
            }

            if (IsReasonableId(itemId, MaxPrototypeIdLength))
                target.BagItems.Add(itemId);
        }
    }

    private static bool IsReasonableId(string? id, int maxLength)
    {
        return !string.IsNullOrWhiteSpace(id) && id.Length <= maxLength;
    }

    private static bool CanUseItem(
        SponsorInventoryItemInfo item,
        string? jobId,
        SponsorInventoryOwnership ownership,
        IPrototypeManager prototype)
    {
        // В раскладку попадает только экипировка: остальные виды применяются своими системами.
        if (item.Kind != SponsorInventoryItemKind.Equipment ||
            !IsReasonableId(item.Prototype, MaxPrototypeIdLength) ||
            !prototype.HasIndex<EntityPrototype>(item.Prototype))
        {
            return false;
        }

        if (!IsUsageAllowed(item, jobId, prototype))
            return false;

        return ownership.IsItemAvailable(item.Id);
    }

    private static IEnumerable<string> GetLoadoutEntityPrototypes(
        LoadoutPrototype loadout,
        IPrototypeManager prototype)
    {
        foreach (var entityPrototype in GetEquipmentLoadoutEntityPrototypes(loadout))
            yield return entityPrototype;

        if (!prototype.Resolve(loadout.StartingGear, out var startingGear))
            yield break;

        foreach (var entityPrototype in GetEquipmentLoadoutEntityPrototypes(startingGear))
            yield return entityPrototype;
    }

    private static IEnumerable<string> GetEquipmentLoadoutEntityPrototypes(IEquipmentLoadout loadout)
    {
        foreach (var entityPrototype in loadout.Equipment.Values)
            yield return entityPrototype.Id;

        foreach (var entityPrototype in loadout.Inhand)
            yield return entityPrototype.Id;

        foreach (var storedPrototypes in loadout.Storage.Values)
        {
            foreach (var entityPrototype in storedPrototypes)
                yield return entityPrototype.Id;
        }
    }

    /// <summary>
    /// Возвращает, разрешено ли использовать предмет выбранной профессии согласно каталогу.
    /// Разрешающие списки профессий и отделов объединяются по OR, а исключение профессии имеет приоритет.
    /// </summary>
    public static bool IsUsageAllowed(
        SponsorInventoryItemInfo item,
        string? jobId,
        IPrototypeManager prototype)
    {
        var usage = item.Usage;
        var hasAllowedJobs = usage.Jobs.Length > 0;
        var hasAllowedDepartments = usage.Departments.Length > 0;
        var hasExcludedJobs = usage.ExcludeJobs.Length > 0;

        if (!hasAllowedJobs && !hasAllowedDepartments && !hasExcludedJobs)
            return true;

        if (jobId == null || !IsReasonableId(jobId, MaxPrototypeIdLength))
            return false;

        if (hasExcludedJobs && usage.ExcludeJobs.Contains(jobId))
            return false;

        if (hasAllowedJobs && usage.Jobs.Contains(jobId))
            return true;

        if (hasAllowedDepartments)
        {
            foreach (var departmentId in usage.Departments)
            {
                if (!prototype.TryIndex<DepartmentPrototype>(departmentId, out var department))
                    continue;

                if (department.Roles.Contains(jobId))
                    return true;
            }
        }

        return !hasAllowedJobs && !hasAllowedDepartments;
    }
}
