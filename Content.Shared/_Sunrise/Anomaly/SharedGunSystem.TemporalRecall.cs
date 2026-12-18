using Content.Shared.Weapons.Ranged.Components;
using Robust.Shared.Containers;
using Robust.Shared.Prototypes;

namespace Content.Shared.Weapons.Ranged.Systems;

public abstract partial class SharedGunSystem
{
    /// <summary>Снимает состояние баллистического магазина или барабана для временного отката.</summary>
    public void CaptureBallisticRecallState(
        Entity<BallisticAmmoProviderComponent> ent,
        out int unspawnedCount,
        List<(EntityUid Uid, EntProtoId? Prototype, bool Spent)> entities)
    {
        unspawnedCount = ent.Comp.UnspawnedCount;
        entities.Clear();
        foreach (var ammo in ent.Comp.Entities)
        {
            var proto = MetaData(ammo).EntityPrototype?.ID;
            var spent = TryComp<CartridgeAmmoComponent>(ammo, out var cartridge) && cartridge.Spent;
            entities.Add((ammo, proto, spent));
        }
    }

    /// <summary>Восстанавливает баллистический контейнер патронов из снимка временной аномалии.</summary>
    public void RestoreBallisticRecallState(
        Entity<BallisticAmmoProviderComponent> ent,
        int unspawnedCount,
        IReadOnlyList<EntityUid> resolvedEntities)
    {
        // Сначала вычищаем текущие патроны контейнера, чтобы восстановить точный порядок из снимка.
        for (var i = ent.Comp.Entities.Count - 1; i >= 0; i--)
        {
            var existing = ent.Comp.Entities[i];
            Containers.Remove(existing, ent.Comp.Container, force: true);
        }

        var previous = ent.Comp.Entities.ToArray();
        ent.Comp.Entities.Clear();
        foreach (var ammo in resolvedEntities)
        {
            if (TerminatingOrDeleted(ammo) || EntityManager.IsQueuedForDeletion(ammo))
                continue;

            if (Containers.Insert(ammo, ent.Comp.Container))
                ent.Comp.Entities.Add(ammo);
        }

        foreach (var existing in previous)
        {
            if (!TerminatingOrDeleted(existing) && Transform(existing).ParentUid != ent.Owner)
                QueueDel(existing);
        }

        ent.Comp.UnspawnedCount = unspawnedCount;
        DirtyField(ent.AsNullable(), nameof(BallisticAmmoProviderComponent.Entities));
        DirtyField(ent.AsNullable(), nameof(BallisticAmmoProviderComponent.UnspawnedCount));
        UpdateBallisticAppearance(ent);
        UpdateAmmoCount(ent.Owner);
    }

    /// <summary>Восстанавливает состояние затвора без повторного досылания патрона.</summary>
    public void RestoreBoltState(Entity<ChamberMagazineAmmoProviderComponent> ent, bool? boltClosed)
    {
        if (ent.Comp.BoltClosed == boltClosed)
            return;

        ent.Comp.BoltClosed = boltClosed;
        Dirty(ent);

        if (boltClosed is { } closed)
        {
            Appearance.SetData(ent.Owner, AmmoVisuals.BoltClosed, closed);
            if (TryComp<Containers.ItemSlots.ItemSlotsComponent>(ent.Owner, out var slots))
                _slots.SetLock((ent.Owner, slots), ChamberSlot, closed);
        }

        UpdateAmmoCount(ent.Owner);
    }

    /// <summary>Обновляет состояние стреляной гильзы и её визуал при откате.</summary>
    public void RestoreCartridgeSpentState(Entity<CartridgeAmmoComponent> ent, bool spent)
    {
        if (ent.Comp.Spent == spent)
            return;

        ent.Comp.Spent = spent;
        DirtyField(ent.AsNullable(), nameof(CartridgeAmmoComponent.Spent));
        Appearance.SetData(ent.Owner, AmmoVisuals.Spent, spent);
    }

    /// <summary>Снимает состояние барабана револьвера для временного отката.</summary>
    public void CaptureRevolverRecallState(
        Entity<RevolverAmmoProviderComponent> ent,
        out int currentIndex,
        out bool?[] chambers,
        List<(EntityUid? Uid, EntProtoId? Prototype, bool Spent)> ammoSlots)
    {
        currentIndex = ent.Comp.CurrentIndex;
        chambers = (bool?[]) ent.Comp.Chambers.Clone();
        ammoSlots.Clear();
        foreach (var slotEnt in ent.Comp.AmmoSlots)
        {
            if (slotEnt is not { } ammo)
            {
                ammoSlots.Add((null, null, false));
                continue;
            }

            var proto = MetaData(ammo).EntityPrototype?.ID;
            var spent = TryComp<CartridgeAmmoComponent>(ammo, out var cartridge) && cartridge.Spent;
            ammoSlots.Add((ammo, proto, spent));
        }
    }

    /// <summary>Восстанавливает барабан револьвера из снимка временной аномалии.</summary>
    public void RestoreRevolverRecallState(
        Entity<RevolverAmmoProviderComponent> ent,
        int currentIndex,
        bool?[] chambers,
        IReadOnlyList<EntityUid?> resolvedSlots)
    {
        var previous = ent.Comp.AmmoSlots.ToArray();
        for (var i = 0; i < ent.Comp.AmmoSlots.Count; i++)
        {
            if (ent.Comp.AmmoSlots[i] is { } existing)
                Containers.Remove(existing, ent.Comp.AmmoContainer, force: true);
            ent.Comp.AmmoSlots[i] = null;
        }

        for (var i = 0; i < ent.Comp.AmmoSlots.Count && i < resolvedSlots.Count; i++)
        {
            if (resolvedSlots[i] is not { } ammo || TerminatingOrDeleted(ammo) || EntityManager.IsQueuedForDeletion(ammo))
                continue;

            if (Containers.Insert(ammo, ent.Comp.AmmoContainer))
                ent.Comp.AmmoSlots[i] = ammo;
        }

        foreach (var existing in previous)
        {
            if (existing is { } uid && !TerminatingOrDeleted(uid) && Transform(uid).ParentUid != ent.Owner)
                QueueDel(uid);
        }

        for (var i = 0; i < ent.Comp.Chambers.Length && i < chambers.Length; i++)
            ent.Comp.Chambers[i] = chambers[i];

        ent.Comp.CurrentIndex = currentIndex;
        UpdateAmmoCount(ent.Owner, prediction: false);
        UpdateRevolverAppearance(ent);
        Dirty(ent);
    }
}
