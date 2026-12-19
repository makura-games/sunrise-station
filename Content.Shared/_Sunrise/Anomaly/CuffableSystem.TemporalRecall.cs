using Content.Shared.Cuffs.Components;

namespace Content.Shared.Cuffs;

public abstract partial class SharedCuffableSystem
{
    /// <summary>
    /// Проверяет, находятся ли указанные наручники уже на сущности.
    /// </summary>
    public bool IsCuffedWith(Entity<CuffableComponent> target, EntityUid cuff) =>
        target.Comp.Container.Contains(cuff);

    /// <summary>
    /// Восстанавливает наручники при откате временной аномалии, сбрасывая флаги снятия.
    /// </summary>
    public bool TryRestoreRecallCuffs(Entity<CuffableComponent> target, EntityUid cuff)
    {
        if (target.Comp.Container.Contains(cuff))
            return true;

        if (!TryComp<HandcuffComponent>(cuff, out var handCuff))
            return false;

        handCuff.Removing = false;
        handCuff.Used = true;
        return TryAddNewCuffs(target.Owner, target.Owner, cuff, target.Comp, handCuff);
    }
}
