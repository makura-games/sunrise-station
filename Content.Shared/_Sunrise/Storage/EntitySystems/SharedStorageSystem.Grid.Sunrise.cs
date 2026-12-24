using Content.Shared.Item;
using Robust.Shared.Prototypes;

#pragma warning disable IDE0130 // Namespace does not match folder structure
namespace Content.Shared.Storage.EntitySystems;

/// <summary>
/// Смена размеров хранилища на лету, вместе с вещами, которые в нём лежат.
/// </summary>
public abstract partial class SharedStorageSystem
{
    /// <summary>
    /// Задаёт хранилищу новую сетку. Вещи, которым в ней не нашлось места, выпадают рядом.
    /// </summary>
    public void SetGrid(Entity<StorageComponent?> ent, List<Box2i> grid)
    {
        if (!Resolve(ent, ref ent.Comp, false))
            return;

        Entity<StorageComponent> storage = (ent, ent.Comp);
        var stored = new Dictionary<EntityUid, ItemStorageLocation>(storage.Comp.StoredItems);
        var displaced = new List<EntityUid>();

        storage.Comp.Grid = new List<Box2i>(grid);
        storage.Comp.StoredItems.Clear();
        UpdateOccupied(storage);

        // Сначала остаются на местах вещи, которые помещаются там же, чтобы содержимое не перемешивалось.
        foreach (var (item, location) in stored)
        {
            if (ItemFitsInGridLocation(item, ent, location))
                PlaceStoredItem(storage, item, location);
            else
                displaced.Add(item);
        }

        foreach (var item in displaced)
        {
            if (TryGetAvailableGridSpace(ent, item, out var location))
            {
                PlaceStoredItem(storage, item, location.Value);
                continue;
            }

            ContainerSystem.Remove(item, storage.Comp.Container);
            TransformSystem.DropNextTo(item, storage.Owner);
        }

        UpdateUI(ent);
    }

    /// <summary>
    /// Задаёт наибольший размер вещей, которые принимает хранилище.
    /// </summary>
    public void SetMaxItemSize(Entity<StorageComponent?> ent, ProtoId<ItemSizePrototype>? size)
    {
        if (!Resolve(ent, ref ent.Comp, false) || ent.Comp.MaxItemSize == size)
            return;

        ent.Comp.MaxItemSize = size;
        Dirty(ent);
    }

    private void PlaceStoredItem(Entity<StorageComponent> ent, EntityUid item, ItemStorageLocation location)
    {
        ent.Comp.StoredItems[item] = location;
        AddOccupiedEntity(ent, item, location);
    }
}
