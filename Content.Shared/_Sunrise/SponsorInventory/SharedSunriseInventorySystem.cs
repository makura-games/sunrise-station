using System.Linq;
using Content.Shared.Inventory;
using Content.Shared.Item;
using Content.Shared.Storage;
using Content.Shared.Storage.EntitySystems;
using Robust.Shared.Containers;
using Robust.Shared.Map;

namespace Content.Shared._Sunrise.SponsorInventory;

/// <summary>
/// Общая для сервера и клиента замена предмета в слоте с переносом содержимого хранилища.
/// </summary>
public abstract partial class SharedSunriseInventorySystem : EntitySystem
{
    [Dependency] protected InventorySystem Inventory = default!;
    [Dependency] protected SharedContainerSystem Container = default!;
    [Dependency] protected SharedStorageSystem Storage = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    /// <summary>
    /// Надевает предмет в слот вместо уже надетого и переносит в него содержимое хранилища прежнего предмета.
    /// При неудаче прежний предмет возвращается на место, а новый остаётся у вызывающего кода.
    /// </summary>
    /// <param name="force">Надевать без проверки возможности экипировки: так собирается предпросмотр.</param>
    public bool TryReplaceSlotItem(EntityUid wearer, string slot, EntityUid item, bool force)
    {
        // Слот считается пустым: занявший его предмет ниже снимается и заменяется.
        if (!force && !Inventory.CanEquip(wearer, item, slot, out _, assumeEmpty: true))
            return false;

        EntityUid? previousItem = null;
        List<EntityUid>? previousStorageItems = null;
        List<(string Slot, EntityUid Item)>? dependentItems = null;
        if (Inventory.TryGetSlotEntity(wearer, slot, out var existing))
        {
            previousItem = existing.Value;

            // Содержимое и зависимые слоты освобождаются до снятия: иначе TryUnequip уронит их на пол.
            previousStorageItems = TakeStorageItems(previousItem.Value);
            dependentItems = TakeDependentSlotItems(wearer, slot);
            if (!Inventory.TryUnequip(wearer, slot, out _, silent: true, force: true, reparent: false))
            {
                MoveStorageItemsOrDelete(previousItem.Value, previousStorageItems);
                ReturnDependentSlotItems(wearer, dependentItems, force: true);
                return false;
            }
        }

        if (Inventory.TryEquip(wearer, item, slot, silent: true, force: force))
        {
            if (previousStorageItems == null || TryMoveStorageItems(item, previousStorageItems))
            {
                if (dependentItems != null)
                    ReturnDependentSlotItems(wearer, dependentItems, force);

                if (previousItem != null)
                    QueueDel(previousItem.Value);

                return true;
            }

            Inventory.TryUnequip(wearer, slot, out _, silent: true, force: true, reparent: false);
        }

        if (previousItem == null)
            return false;

        Inventory.TryEquip(wearer, previousItem.Value, slot, silent: true, force: true);

        if (previousStorageItems != null)
            MoveStorageItemsOrDelete(previousItem.Value, previousStorageItems);

        if (dependentItems != null)
            ReturnDependentSlotItems(wearer, dependentItems, force: true);

        return false;
    }

    /// <summary>
    /// Вынимает предметы из слотов, зависящих от указанного, включая зависимые от них.
    /// </summary>
    private List<(string Slot, EntityUid Item)> TakeDependentSlotItems(EntityUid wearer, string slot)
    {
        var items = new List<(string Slot, EntityUid Item)>();
        if (!Inventory.TryGetSlots(wearer, out var slots))
            return items;

        var pending = new Queue<string>();
        pending.Enqueue(slot);
        while (pending.TryDequeue(out var parent))
        {
            foreach (var slotDef in slots)
            {
                if (slotDef.DependsOn != parent)
                    continue;

                pending.Enqueue(slotDef.Name);
                if (!Inventory.TryGetSlotContainer(wearer, slotDef.Name, out var container, out _) ||
                    container.ContainedEntity is not { } dependent ||
                    !Container.Remove(dependent, container, reparent: false, force: true))
                {
                    continue;
                }

                items.Add((slotDef.Name, dependent));
            }
        }

        return items;
    }

    /// <summary>
    /// Возвращает предметы в зависимые слоты. Не поместившийся предмет кладётся в рюкзак, иначе падает рядом
    /// с носителем, а у куклы предпросмотра в nullspace удаляется, чтобы не остаться сиротой.
    /// </summary>
    private void ReturnDependentSlotItems(EntityUid wearer, List<(string Slot, EntityUid Item)> items, bool force)
    {
        var inNullspace = Transform(wearer).MapID == MapId.Nullspace;
        foreach (var (slot, item) in items)
        {
            if (Inventory.TryEquip(wearer, item, slot, silent: true, force: force))
                continue;

            if (inNullspace)
                QueueDel(item);
            else if (!TryStoreInBack(wearer, item))
                _transform.DropNextTo(item, wearer);
        }
    }

    private bool TryStoreInBack(EntityUid wearer, EntityUid item)
    {
        return Inventory.TryGetSlotEntity(wearer, SunriseInventoryConstants.BackSlot, out var back) &&
               TryComp<StorageComponent>(back, out var storage) &&
               TryComp<ItemComponent>(item, out var itemComp) &&
               Storage.TryGetAvailableGridSpace((back.Value, storage), (item, itemComp), out var location) &&
               Storage.InsertAt((back.Value, storage), (item, itemComp), location.Value, out _, playSound: false, stackAutomatically: false);
    }

    private List<EntityUid> TakeStorageItems(EntityUid storageEntity)
    {
        var items = new List<EntityUid>();
        if (!TryComp<StorageComponent>(storageEntity, out var storage))
            return items;

        foreach (var contained in storage.Container.ContainedEntities.ToArray())
        {
            if (!Container.Remove(contained, storage.Container, reparent: false, force: true))
                continue;

            items.Add(contained);
        }

        return items;
    }

    private bool TryMoveStorageItems(EntityUid storageEntity, List<EntityUid> items)
    {
        if (!TryComp<StorageComponent>(storageEntity, out var storage))
            return items.Count == 0;

        var inserted = new List<EntityUid>();
        foreach (var item in items)
        {
            if (!TryComp<ItemComponent>(item, out var itemComp) ||
                !Storage.TryGetAvailableGridSpace((storageEntity, storage), (item, itemComp), out var location) ||
                !Storage.InsertAt((storageEntity, storage), (item, itemComp), location.Value, out _, playSound: false, stackAutomatically: false))
            {
                foreach (var insertedItem in inserted)
                {
                    Container.Remove(insertedItem, storage.Container, reparent: false, force: true);
                }

                return false;
            }

            inserted.Add(item);
        }

        return true;
    }

    private void MoveStorageItemsOrDelete(EntityUid storageEntity, List<EntityUid> items)
    {
        if (TryMoveStorageItems(storageEntity, items))
            return;

        foreach (var item in items)
        {
            QueueDel(item);
        }
    }
}
