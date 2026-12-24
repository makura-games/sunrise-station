using Content.Shared._Sunrise.Modsuit;
using Content.Shared._Sunrise.Modsuit.Components;
using Content.Shared.Clothing;
using Content.Shared.Clothing.EntitySystems;
using Content.Shared.Item;
using Robust.Shared.Containers;
using Robust.Shared.Serialization.Manager;

namespace Content.Client._Sunrise.Modsuit.Systems;

/// <summary>
/// Слои деталей и модулей на владельце костюма.
/// </summary>
public sealed partial class ModsuitSystem
{
    [Dependency] private ISerializationManager _serialization = default!;
    [Dependency] private SharedItemSystem _item = default!;

    private void InitializeVisuals()
    {
        // Накладки рисуются поверх самой детали.
        SubscribeLocalEvent<ModsuitComponent, GetEquipmentVisualsEvent>(OnModsuitVisuals, after: [typeof(ClothingSystem)]);
        SubscribeLocalEvent<ModsuitPartComponent, GetEquipmentVisualsEvent>(OnPartVisuals, after: [typeof(ClothingSystem)]);
        SubscribeLocalEvent<ModsuitModuleComponent, EntGotInsertedIntoContainerMessage>(OnModuleGotInserted);
        SubscribeLocalEvent<ModsuitModuleComponent, EntGotRemovedFromContainerMessage>(OnModuleGotRemoved);
    }

    private void OnModsuitVisuals(Entity<ModsuitComponent> ent, ref GetEquipmentVisualsEvent args)
    {
        AddModuleLayers(ent, ent, args);
    }

    private void OnPartVisuals(Entity<ModsuitPartComponent> ent, ref GetEquipmentVisualsEvent args)
    {
        if (ent.Comp.Sealed)
            AddLayers(ent, ent.Comp.SealedLayers, args);

        if (TryComp<ModsuitComponent>(ent.Comp.Modsuit, out var modsuit))
            AddModuleLayers((ent.Comp.Modsuit.Value, modsuit), ent, args);
    }

    private void OnModuleGotInserted(Entity<ModsuitModuleComponent> ent, ref EntGotInsertedIntoContainerMessage args)
    {
        RefreshModuleVisuals(ent, args.Container.Owner);
    }

    private void OnModuleGotRemoved(Entity<ModsuitModuleComponent> ent, ref EntGotRemovedFromContainerMessage args)
    {
        RefreshModuleVisuals(ent, args.Container.Owner);
    }

    private void RefreshModuleVisuals(Entity<ModsuitModuleComponent> ent, EntityUid owner)
    {
        if (TryComp<ModsuitComponent>(owner, out var modsuit))
            _item.VisualsChanged(GetAnchor((owner, modsuit), ent));
    }

    /// <summary>
    /// Перерисовывает накладки модуля на владельце костюма.
    /// </summary>
    public void RefreshModuleVisuals(Entity<ModsuitModuleComponent?> module)
    {
        if (Resolve(module, ref module.Comp, false) && module.Comp.Modsuit is { } modsuit)
            RefreshModuleVisuals((module, module.Comp), modsuit);
    }

    private void AddModuleLayers(Entity<ModsuitComponent> ent, EntityUid anchor, GetEquipmentVisualsEvent args)
    {
        foreach (var module in GetModules(ent))
        {
            if (GetAnchor(ent, module) != anchor)
                continue;

            var ev = new ModsuitModuleGetVisualsEvent(module.Comp.Enabled);
            RaiseLocalEvent(module, ref ev);
            AddLayers(module, ev.Active ? module.Comp.ActiveLayers : module.Comp.IdleLayers, args);
        }
    }

    private void AddLayers(EntityUid source, List<PrototypeLayerData> layers, GetEquipmentVisualsEvent args)
    {
        for (var i = 0; i < layers.Count; i++)
        {
            // Система одежды меняет полученные слои под вид владельца, поэтому отдаём ей копии.
            args.Layers.Add(($"modsuit-{source}-{i}", _serialization.CreateCopy(layers[i], notNullableOverride: true)));
        }
    }
}
