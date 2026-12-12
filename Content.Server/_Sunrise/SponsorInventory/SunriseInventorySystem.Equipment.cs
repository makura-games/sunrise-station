using Content.Shared._Sunrise.SponsorInventory;
using Content.Shared.Clothing;
using Content.Shared.Item;
using Content.Shared.Preferences;
using Content.Shared.Preferences.Loadouts;
using Content.Shared.Storage;
using Content.Sunrise.Interfaces.Shared;
using Robust.Shared.Player;

namespace Content.Server._Sunrise.SponsorInventory;

public sealed partial class SunriseInventorySystem
{
    /// <summary>
    /// Применяет раскладку к заспавненному мобу. Владение сверяется здесь же, в момент выдачи:
    /// предмет с истёкшей записью не выдаётся, даже если раскладка сохранена с ним.
    /// </summary>
    public bool TryApplyInventory(
        EntityUid mob,
        SunriseInventoryProfile profile,
        string? jobId,
        ICommonSession session)
    {
        if (_manager == null || !_manager.TryGetOwnership(session.UserId, out var ownership))
            return false;

        var validInventory = SunriseInventoryValidation.EnsureValid(profile, _prototype, ownership);
        var selection = SunriseInventoryValidation.GetEffectiveSelection(validInventory, jobId);
        if (selection.IsEmpty())
            return true;

        var catalog = ownership.Catalog;
        var usedItems = new HashSet<string>();
        // Обычный loadout уже выдан к этому моменту; спонсорские предметы являются отдельным слоем замены экипировки.
        foreach (var (slot, itemId) in selection.SlotItems)
        {
            if (usedItems.Contains(itemId) || !catalog.TryGetItem(itemId, out var item))
                continue;

            if (!TryEquipSponsorItem(mob, slot, item))
                continue;

            usedItems.Add(itemId);
        }

        if (!Inventory.TryGetSlotEntity(mob, SunriseInventoryConstants.BackSlot, out var backEntity) ||
            !TryComp<StorageComponent>(backEntity, out var storage))
        {
            return true;
        }

        foreach (var itemId in selection.BagItems)
        {
            if (!usedItems.Add(itemId) || !catalog.TryGetItem(itemId, out var item))
                continue;

            TryStoreSponsorItem(backEntity.Value, storage, item);
        }

        return true;
    }

    /// <summary>
    /// Удаляет с моба предметы каталога, выданные обычным loadout без действующего владения:
    /// префы не трогаются, пока владение неизвестно, а запись могла истечь уже после их проверки.
    /// </summary>
    private void RemoveUnavailableLoadoutItems(
        EntityUid mob,
        HumanoidCharacterProfile profile,
        string? jobId,
        ICommonSession session)
    {
        if (_manager is not { } manager || jobId == null)
            return;

        var jobLoadoutId = LoadoutSystem.GetJobPrototype(jobId);
        if (!profile.Loadouts.TryGetValue(jobLoadoutId, out var loadout))
        {
            // Так же, как в StationSpawningSystem: недостающий loadout собирается по умолчанию без сессии.
            loadout = new RoleLoadout(jobLoadoutId);
            loadout.SetDefault(profile, null, _prototype);
        }

        var unavailable = new HashSet<string>();
        foreach (var group in loadout.SelectedLoadouts.Values)
        {
            foreach (var selected in group)
            {
                if (_prototype.Resolve(selected.Prototype, out var loadoutProto))
                    SunriseInventoryValidation.AddUnavailableLoadoutPrototypes(loadoutProto, _prototype, manager, session.UserId, unavailable);
            }
        }

        if (unavailable.Count == 0)
            return;

        var found = new List<EntityUid>();
        CollectContainedByPrototype(mob, unavailable, found);
        foreach (var entity in found)
        {
            QueueDel(entity);
        }
    }

    private void CollectContainedByPrototype(EntityUid uid, HashSet<string> prototypes, List<EntityUid> found)
    {
        foreach (var container in Container.GetAllContainers(uid))
        {
            foreach (var contained in container.ContainedEntities)
            {
                if (MetaData(contained).EntityPrototype?.ID is { } id && prototypes.Contains(id))
                    found.Add(contained);
                else
                    CollectContainedByPrototype(contained, prototypes, found);
            }
        }
    }

    private bool TryEquipSponsorItem(EntityUid mob, string slot, SponsorInventoryItemInfo item)
    {
        var spawned = _spawnGuard.SpawnAllowed(item.Prototype, Transform(mob).Coordinates);
        if (TryReplaceSlotItem(mob, slot, spawned, force: false))
            return true;

        QueueDel(spawned);
        return false;
    }

    private bool TryStoreSponsorItem(EntityUid storageEntity, StorageComponent storage, SponsorInventoryItemInfo item)
    {
        var spawned = _spawnGuard.SpawnAllowed(item.Prototype, Transform(storageEntity).Coordinates);
        if (!TryComp<ItemComponent>(spawned, out var itemComp))
        {
            QueueDel(spawned);
            return false;
        }

        if (Storage.CanInsert(storageEntity, spawned, out _, storageComp: storage, item: itemComp) &&
            Storage.TryGetAvailableGridSpace((storageEntity, storage), (spawned, itemComp), out var location) &&
            Storage.InsertAt((storageEntity, storage), (spawned, itemComp), location.Value, out _, playSound: false, stackAutomatically: false))
        {
            return true;
        }

        QueueDel(spawned);
        return false;
    }
}
