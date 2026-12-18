using Content.Shared.Weapons.Ranged.Components;

#pragma warning disable IDE0130 // partial должен лежать в ванильном namespace
namespace Content.Shared.Weapons.Ranged.Systems;

public abstract partial class SharedGunSystem
{
    // Пополнение патронов для ДМ арены

    /// <summary>
    /// Заменяет патроны магазина на полный запас. Ничего не делает без Proto.
    /// </summary>
    public void RefillBallisticAmmo(Entity<BallisticAmmoProviderComponent> entity)
    {
        if (entity.Comp.Proto == null)
            return;

        foreach (var ent in entity.Comp.Entities)
        {
            Containers.Remove(ent, entity.Comp.Container);
            PredictedQueueDel(ent);
        }

        entity.Comp.Entities.Clear();
        SetBallisticUnspawned(entity, entity.Comp.Capacity);
        UpdateBallisticAppearance(entity);
        Dirty(entity);
    }

    /// <summary>
    /// Удаляет гильзы и патроны и заряжает все камеры.
    /// </summary>
    public void RefillRevolver(Entity<RevolverAmmoProviderComponent> entity)
    {
        var comp = entity.Comp;

        for (var i = 0; i < comp.AmmoSlots.Count; i++)
        {
            if (comp.AmmoSlots[i] is { } spent)
            {
                Containers.Remove(spent, comp.AmmoContainer);
                PredictedQueueDel(spent);
                comp.AmmoSlots[i] = null;
            }

            if (i < comp.Chambers.Length)
                comp.Chambers[i] = true;
        }

        UpdateRevolverAppearance(entity);
        Dirty(entity);
    }
}
