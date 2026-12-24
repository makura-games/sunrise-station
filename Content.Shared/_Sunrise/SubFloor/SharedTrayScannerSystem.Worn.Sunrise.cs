using Content.Shared.Inventory;

#pragma warning disable IDE0130 // Namespace does not match folder structure
namespace Content.Shared.SubFloor;

/// <summary>
/// Поддержка сканера, который появился у уже надетой вещи или пропал с неё.
/// </summary>
public abstract partial class SharedTrayScannerSystem
{
    [Dependency] private InventorySystem _wornInventory = default!;

    [SubscribeLocalEvent]
    private void OnWornStartup(Entity<TrayScannerComponent> ent, ref ComponentStartup args)
    {
        if (_wornInventory.TryGetContainingSlot(ent.Owner, out _))
            OnEquip(Transform(ent).ParentUid);
    }

    [SubscribeLocalEvent]
    private void OnWornShutdown(Entity<TrayScannerComponent> ent, ref ComponentShutdown args)
    {
        if (_wornInventory.TryGetContainingSlot(ent.Owner, out _))
            OnUnequip(Transform(ent).ParentUid);
    }
}
