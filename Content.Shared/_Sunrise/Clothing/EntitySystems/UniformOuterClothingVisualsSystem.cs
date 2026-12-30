using Content.Shared._Sunrise.Clothing.Components;
using Content.Shared.Clothing.Components;
using Content.Shared.Clothing.EntitySystems;
using Content.Shared.Inventory;
using Content.Shared.Inventory.Events;
using Content.Shared.Tag;
using Robust.Shared.Prototypes;

namespace Content.Shared._Sunrise.Clothing.EntitySystems;

/// <summary>
/// Пересчитывает спрайты одежды при изменении инвентаря и облика хамелеона.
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
        if (TryGetVisuals(args.Equipment, out var visuals))
            _clothing.SetEquippedState(args.Equipment, visuals.UncoveredState);
        RelayToClothing(wearer.Owner);
    }

    [SubscribeLocalEvent]
    private void OnChameleonVisualsChanged(Entity<ChameleonClothingComponent> ent, ref SunriseChameleonVisualsChangedEvent args)
    {
        ResetEquippedState(ent.Owner);

        if (ent.Comp.User is { } wearer && HasComp<InventoryComponent>(wearer))
            RelayToClothing(wearer);
    }

    /// <summary>
    /// Пересчитывает state у всех надетых вещей с компонентом UniformOuterClothingVisualsComponent,
    /// а также у хамелиона.
    /// </summary>
    private void RelayToClothing(EntityUid wearer)
    {
        var enumerator = _inventory.GetSlotEnumerator((wearer, null));
        while (enumerator.NextItem(out var item))
        {
            if (!TryGetVisuals(item, out var visuals))
                continue;

            var covered = IsCovered(wearer, visuals);
            _clothing.SetEquippedState(item, covered ? visuals.CoveredState : visuals.UncoveredState);
        }
    }

    private void ResetEquippedState(EntityUid item)
    {
        if (TryGetVisuals(item, out var visuals))
        {
            _clothing.SetEquippedState(item, visuals.UncoveredState);
        }
        else if (TryGetChameleonPrototype(item, out var prototype) &&
                 prototype.TryComp<ClothingComponent>(out var clothing, Factory))
        {
            _clothing.SetEquippedState(item, clothing.EquippedState);
        }
    }

    private bool TryGetVisuals(EntityUid item, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out UniformOuterClothingVisualsComponent? visuals)
    {
        if (TryGetChameleonPrototype(item, out var prototype))
            return prototype.TryComp(out visuals, Factory);

        return TryComp(item, out visuals);
    }

    private bool TryGetChameleonPrototype(EntityUid item, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out EntityPrototype? prototype)
    {
        prototype = null;
        return TryComp<ChameleonClothingComponent>(item, out var chameleon) &&
               !string.IsNullOrEmpty(chameleon.Default) &&
               ProtoMan.Resolve(chameleon.Default, out prototype);
    }

    private bool IsCovered(EntityUid wearer, UniformOuterClothingVisualsComponent comp)
    {
        foreach (var rule in comp.CoverRules)
        {
            var slots = _inventory.GetSlotEnumerator((wearer, null), rule.Slots);
            while (slots.NextItem(out var item))
            {
                if (rule.RequiredTag == null)
                    return true;

                if (TryGetChameleonPrototype(item, out var prototype))
                {
                    if (prototype.TryComp<TagComponent>(out var tag, Factory) && _tag.HasTag(tag, rule.RequiredTag.Value))
                        return true;
                }
                else if (_tag.HasTag(item, rule.RequiredTag.Value))
                {
                    return true;
                }
            }
        }

        return false;
    }
}
