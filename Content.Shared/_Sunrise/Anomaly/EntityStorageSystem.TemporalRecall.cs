using Content.Shared.Storage.Components;

namespace Content.Shared.Storage.EntitySystems;

public abstract partial class SharedEntityStorageSystem
{
    /// <summary>
    /// Применяет сохранённое состояние открытости шкафа или ящика без затягивания посторонних объектов с пола.
    /// </summary>
    public void RestoreRecallOpenState(Entity<EntityStorageComponent> target, bool open)
    {
        var comp = target.Comp;
        if (comp.Open == open)
        {
            ModifyComponents(target, comp);
            return;
        }

        comp.Open = open;
        Dirty(target, comp);

        if (open)
        {
            EmptyContents(target, comp);
            ModifyComponents(target, comp);
            ReleaseGas(target, comp);
            return;
        }

        ModifyComponents(target, comp);
    }
}
