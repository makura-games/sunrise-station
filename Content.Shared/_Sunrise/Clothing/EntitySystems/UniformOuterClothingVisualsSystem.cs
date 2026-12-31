using System.Diagnostics.CodeAnalysis;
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
        ResetEquippedState(args.Equipment);
        RelayToClothing(wearer.Owner);
    }

    [SubscribeLocalEvent]
    private void OnChameleonVisualsChanged(Entity<ChameleonClothingComponent> ent, ref SunriseChameleonVisualsChangedEvent args)
    {
        if (ent.Comp.User is { } wearer && HasComp<InventoryComponent>(wearer))
        {
            RelayToClothing(wearer);
            return;
        }

        ResetEquippedState(ent.Owner);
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
            UpdateEquippedState(wearer, item);
        }
    }

    private void UpdateEquippedState(EntityUid wearer, EntityUid item)
    {
        if (TryGetVisuals(item, out var visuals))
        {
            var covered = IsCovered(wearer, visuals);
            _clothing.SetEquippedState(item, covered ? visuals.CoveredState : visuals.UncoveredState);
        }
        else
        {
            ResetEquippedState(item);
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

    private bool TryGetVisuals(EntityUid item, [NotNullWhen(true)] out UniformOuterClothingVisualsComponent? visuals)
    {
        if (TryGetChameleonPrototype(item, out var prototype))
            return prototype.TryComp(out visuals, Factory);

        return TryComp(item, out visuals);
    }

    private bool TryGetChameleonPrototype(EntityUid item, [NotNullWhen(true)] out EntityPrototype? prototype)
    {
        prototype = null;
        return TryComp<ChameleonClothingComponent>(item, out var chameleon) &&
               !string.IsNullOrEmpty(chameleon.Default) &&
               ProtoMan.TryIndex(chameleon.Default, out prototype);
    }

    private bool IsCovered(EntityUid wearer, UniformOuterClothingVisualsComponent comp)
    {
        foreach (var rule in comp.CoverRules)
        {
            var slots = _inventory.GetSlotEnumerator((wearer, null), rule.Slots);
            while (slots.NextItem(out var item))
            {
                if (rule.RequiredTag is not { } requiredTag || HasTag(item, requiredTag))
                    return true;
            }
        }

        return false;
    }

    private bool HasTag(EntityUid item, ProtoId<TagPrototype> tag)
    {
        if (TryGetChameleonPrototype(item, out var prototype))
            return prototype.TryComp<TagComponent>(out var tagComp, Factory) && _tag.HasTag(tagComp, tag);

        return _tag.HasTag(item, tag);
    }
}
