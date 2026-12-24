using Content.Shared._Sunrise.Modsuit.Components.Modules;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Popups;

namespace Content.Shared._Sunrise.Modsuit.Systems.Modules;

/// <summary>
/// Убирает оружие владельца костюма в скрытую кобуру и возвращает его в руку.
/// </summary>
public sealed partial class HolsterModsuitModuleSystem : EntitySystem
{
    [Dependency] private ItemSlotsSystem _itemSlots = default!;
    [Dependency] private SharedPopupSystem _popup = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<HolsterModsuitModuleComponent, ModsuitModuleUsedEvent>(OnUsed);
    }

    private void OnUsed(Entity<HolsterModsuitModuleComponent> ent, ref ModsuitModuleUsedEvent args)
    {
        if (!_itemSlots.TryGetSlot(ent.Owner, ent.Comp.SlotId, out var slot))
            return;

        if (slot.HasItem)
        {
            args.Handled = _itemSlots.TryEjectToHands(ent, slot, args.Wearer, excludeUserAudio: true);
            return;
        }

        args.Handled = _itemSlots.TryInsertFromHand(ent, slot, args.Wearer, excludeUserAudio: true);

        if (!args.Handled)
            _popup.PopupEntity(Loc.GetString("modsuit-holster-nothing"), args.Wearer, args.Wearer);
    }
}
