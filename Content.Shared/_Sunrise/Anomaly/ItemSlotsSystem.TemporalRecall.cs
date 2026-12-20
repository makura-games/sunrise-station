namespace Content.Shared.Containers.ItemSlots;

public sealed partial class ItemSlotsSystem
{
    /// <summary>Собирает все занятые слоты сущности для снимка временной аномалии.</summary>
    public void CaptureRecallSlots(Entity<ItemSlotsComponent> ent, List<(string SlotId, EntityUid Item)> destination)
    {
        destination.Clear();
        foreach (var (slotId, slot) in ent.Comp.Slots)
        {
            if (slot.ContainerSlot?.ContainedEntity is { } item)
                destination.Add((slotId, item));
        }
    }

    /// <summary>Принудительно возвращает предмет в указанный слот контейнера.</summary>
    public bool TryRestoreRecallSlot(
        Entity<ItemSlotsComponent> ent,
        string slotId,
        EntityUid item,
        bool deleteDisplaced = false)
    {
        if (!ent.Comp.Slots.TryGetValue(slotId, out var slot) || slot.ContainerSlot is not { } container)
            return false;

        if (container.ContainedEntity == item)
            return true;

        if (container.ContainedEntity is { } existing)
        {
            _containers.Remove(existing, container, force: true);
            if (deleteDisplaced)
                QueueDel(existing);
        }

        return _containers.Insert(item, container, force: true);
    }
}
