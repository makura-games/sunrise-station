using Content.Shared.Silicons.Borgs.Components;

// ReSharper disable once CheckNamespace
namespace Content.Shared.Silicons.Borgs;

public abstract partial class SharedBorgSystem
{
    /// <summary>Восстанавливает соответствие рук сохранённым предметам после отката замены модуля.</summary>
    public void RestoreModuleItems(Entity<ItemBorgModuleComponent> module, Dictionary<string, EntityUid> storedItems)
    {
        module.Comp.StoredItems = new Dictionary<string, EntityUid>(storedItems);
        Dirty(module);
    }
}
