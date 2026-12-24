using Content.Shared._Sunrise.Modsuit.Components.Modules;
using Content.Shared.Cuffs;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction.Components;
using Content.Shared.Inventory;
using Robust.Shared.Containers;
using Robust.Shared.Prototypes;

namespace Content.Shared._Sunrise.Modsuit.Systems.Modules;

/// <summary>
/// Выдвигает встроенные инструменты модуля в руки владельца и убирает их обратно.
/// </summary>
public sealed partial class ItemModsuitModuleSystem : EntitySystem
{
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedModsuitSystem _modsuit = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<ItemModsuitModuleComponent, ComponentInit>(OnInit);
        SubscribeLocalEvent<ItemModsuitModuleComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<ItemModsuitModuleComponent, ModsuitModuleUseAttemptEvent>(OnUseAttempt);
        SubscribeLocalEvent<ItemModsuitModuleComponent, ModsuitModuleEnabledEvent>(OnEnabled);
        SubscribeLocalEvent<ItemModsuitModuleComponent, ModsuitModuleDisabledEvent>(OnDisabled);
        SubscribeLocalEvent<ModsuitModuleItemComponent, ComponentShutdown>(OnItemShutdown);

        Subs.SubscribeWithRelay<ModsuitModuleItemComponent, BeforeTargetHandcuffedEvent>(OnBeforeHandcuffed, inventory: false);
    }

    private void OnInit(Entity<ItemModsuitModuleComponent> ent, ref ComponentInit args)
    {
        ent.Comp.Container = _container.EnsureContainer<Container>(ent.Owner, ItemModsuitModuleComponent.ContainerId);
    }

    private void OnMapInit(Entity<ItemModsuitModuleComponent> ent, ref MapInitEvent args)
    {
        foreach (var prototype in ent.Comp.Items)
        {
            SpawnItem(ent, prototype);
        }
    }

    private void OnUseAttempt(Entity<ItemModsuitModuleComponent> ent, ref ModsuitModuleUseAttemptEvent args)
    {
        if (_hands.CountFreeHands(args.Wearer) >= ent.Comp.ItemEntities.Count)
            return;

        args.Cancelled = true;
        args.Reason = "modsuit-popup-hands-full";
    }

    private void OnEnabled(Entity<ItemModsuitModuleComponent> ent, ref ModsuitModuleEnabledEvent args)
    {
        foreach (var item in ent.Comp.ItemEntities)
        {
            if (_hands.TryPickupAnyHand(args.Wearer, item, checkActionBlocker: false, animate: false))
                EnsureComp<UnremoveableComponent>(item);
        }
    }

    private void OnDisabled(Entity<ItemModsuitModuleComponent> ent, ref ModsuitModuleDisabledEvent args)
    {
        foreach (var item in ent.Comp.ItemEntities)
        {
            if (TerminatingOrDeleted(item))
                continue;

            RemComp<UnremoveableComponent>(item);
            _container.Insert(item, ent.Comp.Container);
        }
    }

    private void OnBeforeHandcuffed(Entity<ModsuitModuleItemComponent> ent, ref BeforeTargetHandcuffedEvent args)
    {
        if (ent.Comp.Module is { } module)
            _modsuit.DisableModule(module);
    }

    private void OnItemShutdown(Entity<ModsuitModuleItemComponent> ent, ref ComponentShutdown args)
    {
        if (!TryComp<ItemModsuitModuleComponent>(ent.Comp.Module, out var comp) || TerminatingOrDeleted(ent.Comp.Module))
            return;

        // Инструмент исчезает вместе с оторванной рукой, поэтому модуль собирает его заново.
        Entity<ItemModsuitModuleComponent> module = (ent.Comp.Module.Value, comp);
        comp.ItemEntities.Remove(ent);
        _modsuit.DisableModule(module.Owner);

        if (Prototype(ent) is { } prototype)
            SpawnItem(module, prototype.ID);
    }

    private void SpawnItem(Entity<ItemModsuitModuleComponent> ent, EntProtoId prototype)
    {
        if (!PredictedTrySpawnInContainer(prototype, ent.Owner, ItemModsuitModuleComponent.ContainerId, out var item))
            return;

        var comp = EnsureComp<ModsuitModuleItemComponent>(item.Value);
        comp.Module = ent;
        Dirty(item.Value, comp);

        ent.Comp.ItemEntities.Add(item.Value);
        Dirty(ent);
    }
}
