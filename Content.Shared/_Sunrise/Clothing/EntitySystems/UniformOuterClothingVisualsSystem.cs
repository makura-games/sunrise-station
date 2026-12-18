using Content.Shared._Sunrise.Clothing.Components;
using Content.Shared.Clothing.EntitySystems;
using Content.Shared.Inventory;
using Content.Shared.Inventory.Events;
using Content.Shared.Tag;

namespace Content.Shared._Sunrise.Clothing.EntitySystems;

/// <summary>
/// Пересчитывает state одетой одежды при изменении инвентаря носителя.
/// </summary>
public sealed partial class UniformOuterClothingVisualsSystem : EntitySystem
{
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private ClothingSystem _clothing = default!;
    [Dependency] private TagSystem _tag = default!;

    [SubscribeLocalEvent]
    private void OnDidEquip(Entity<InventoryComponent> wearer, ref DidEquipEvent args)
    {
        RelayToClothing(wearer.Owner);
    }

    [SubscribeLocalEvent]
    private void OnDidUnequip(Entity<InventoryComponent> wearer, ref DidUnequipEvent args)
    {
        RelayToClothing(wearer.Owner);
    }

    /// <summary>
    /// Пересчитывает state у всех надетых вещей с компонентом UniformOuterClothingVisualsComponent.
    /// </summary>
    private void RelayToClothing(EntityUid wearer)
    {
        var enumerator = _inventory.GetSlotEnumerator((wearer, null));
        while (enumerator.NextItem(out var item))
        {
            if (!TryComp<UniformOuterClothingVisualsComponent>(item, out var comp))
                continue;

            var covered = IsCovered(wearer, comp);
            _clothing.SetEquippedState(item, covered ? comp.CoveredState : comp.UncoveredState);
        }
    }

    private bool IsCovered(EntityUid wearer, UniformOuterClothingVisualsComponent comp)
    {
        foreach (var rule in comp.CoverRules)
        {
            var slots = _inventory.GetSlotEnumerator((wearer, null), rule.Slots);
            while (slots.NextItem(out var item))
            {
                if (rule.RequiredTag == null || _tag.HasTag(item, rule.RequiredTag.Value))
                    return true;
            }
        }

        return false;
    }
}
