using Content.Shared.Materials;
using Robust.Shared.Prototypes;

namespace Content.Shared.Materials;

public abstract partial class SharedMaterialStorageSystem
{
    /// <summary>Восстанавливает локальный запас материалов хранилища без обращения к удалённым силосам.</summary>
    public void RestoreLocalMaterials(
        Entity<MaterialStorageComponent> ent,
        IReadOnlyDictionary<ProtoId<MaterialPrototype>, int> saved)
    {
        ent.Comp.Storage.Clear();
        foreach (var (material, amount) in saved)
        {
            if (amount > 0)
                ent.Comp.Storage[material] = amount;
        }

        var ev = new MaterialAmountChangedEvent();
        RaiseLocalEvent(ent.Owner, ref ev);
        Dirty(ent);
    }
}
