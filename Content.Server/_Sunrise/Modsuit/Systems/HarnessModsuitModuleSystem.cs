using Content.Server._Sunrise.Modsuit.Components;
using Content.Shared._Sunrise.Modsuit;
using Content.Shared._Sunrise.Modsuit.Systems;
using Content.Shared.Hands;
using Content.Shared.Inventory;
using Content.Shared.Popups;
using Content.Shared.Throwing;
using Content.Shared.Whitelist;
using Robust.Server.Containers;
using Robust.Shared.Timing;

namespace Content.Server._Sunrise.Modsuit.Systems;

/// <summary>
/// Ловит выпавшее из рук владельца оружие и вешает его обратно на костюм.
/// </summary>
public sealed partial class HarnessModsuitModuleSystem : EntitySystem
{
    [Dependency] private ContainerSystem _container = default!;
    [Dependency] private EntityWhitelistSystem _whitelist = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private SharedModsuitSystem _modsuit = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    [Dependency] private EntityQuery<HarnessModsuitModuleComponent> _harnessQuery;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<HarnessModsuitModuleComponent, ModsuitModuleEnabledEvent>(OnEnabled);
        SubscribeLocalEvent<HarnessModsuitModuleComponent, ModsuitModuleDisabledEvent>(OnDisabled);
        SubscribeLocalEvent<ModsuitHarnessWearerComponent, DidUnequipHandEvent>(OnDidUnequipHand);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var query = EntityQueryEnumerator<ModsuitHarnessWearerComponent>();
        while (query.MoveNext(out var uid, out var wearer))
        {
            if (_harnessQuery.TryComp(wearer.Module, out var harness)
                && harness.DroppedItem is { } item
                && harness.ReturnTime <= _timing.CurTime)
            {
                if (TerminatingOrDeleted(item))
                {
                    harness.DroppedItem = null;
                    continue;
                }

                if (HasComp<ThrownItemComponent>(item))
                    continue;

                harness.DroppedItem = null;
                TryReturnItem((wearer.Module, harness), uid, item);
            }
        }
    }

    private void OnEnabled(Entity<HarnessModsuitModuleComponent> ent, ref ModsuitModuleEnabledEvent args)
    {
        EnsureComp<ModsuitHarnessWearerComponent>(args.Wearer).Module = ent;
    }

    private void OnDisabled(Entity<HarnessModsuitModuleComponent> ent, ref ModsuitModuleDisabledEvent args)
    {
        ent.Comp.DroppedItem = null;
        RemComp<ModsuitHarnessWearerComponent>(args.Wearer);
    }

    private void OnDidUnequipHand(Entity<ModsuitHarnessWearerComponent> ent, ref DidUnequipHandEvent args)
    {
        if (!_harnessQuery.TryComp(ent.Comp.Module, out var harness) || !_whitelist.IsValid(harness.Whitelist, args.Unequipped))
            return;

        harness.DroppedItem = args.Unequipped;
        harness.ReturnTime = _timing.CurTime + harness.ReturnDelay;
    }

    private void TryReturnItem(Entity<HarnessModsuitModuleComponent> ent, EntityUid wearer, EntityUid item)
    {
        if (!CanReturnItem(ent, wearer, item)
            || !_modsuit.TryGetModsuit(ent.Owner, out var modsuit)
            || !_modsuit.HasCharge(modsuit.Value, ent.Comp.ReturnCost)
            || !_inventory.TryEquip(wearer, item, ent.Comp.Slot, silent: true))
        {
            return;
        }

        _modsuit.ChangeCharge(modsuit.Value, -ent.Comp.ReturnCost);
        _popup.PopupEntity(Loc.GetString("modsuit-harness-returned", ("item", item)), wearer, wearer);
    }

    private bool CanReturnItem(Entity<HarnessModsuitModuleComponent> ent, EntityUid wearer, EntityUid item)
    {
        // Брошенное нарочно и уже кем-то поднятое оружие сбруя не трогает.
        return !TerminatingOrDeleted(item)
               && !HasComp<ThrownItemComponent>(item)
               && !_container.IsEntityInContainer(item)
               && !_inventory.TryGetSlotEntity(wearer, ent.Comp.Slot, out _)
               && _transform.InRange(wearer, item, ent.Comp.Range);
    }
}
