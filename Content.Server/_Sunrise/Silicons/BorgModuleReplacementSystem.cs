using System.Linq;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Silicons.Borgs;
using Content.Shared.Silicons.Borgs.Components;
using Content.Shared.Storage;
using Content.Shared.Whitelist;
using Content.Shared.Weapons.Ranged.Components;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.Server._Sunrise.Silicons;

/// <summary>Заменяет комплект модулей борга с откатом при ошибке установки или завершающего действия.</summary>
public sealed partial class BorgModuleReplacementSystem : EntitySystem
{
    [Dependency] private SharedBorgSystem _borg = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private EntityQuery<ItemBorgModuleComponent> _itemModuleQuery = default!;
    [Dependency] private EntityQuery<BorgModuleComponent> _borgModuleQuery = default!;
    [Dependency] private EntityQuery<StorageComponent> _storageQuery = default!;
    [Dependency] private EntityQuery<ItemSlotsComponent> _itemSlotsQuery = default!;
    [Dependency] private EntityQuery<BallisticAmmoProviderComponent> _ballisticAmmoQuery = default!;

    public bool TryReplaceModules(Entity<BorgChassisComponent> borg, IReadOnlyList<EntProtoId> modules,
        EntityWhitelist? whitelist, Func<bool>? beforeCommit = null)
    {
        if (TerminatingOrDeleted(borg.Owner) || EntityManager.IsQueuedForDeletion(borg.Owner))
            return false;

        var oldModules = borg.Comp.ModuleContainer.ContainedEntities.ToArray();
        var newModules = new List<EntityUid>();
        var originals = new Dictionary<EntityUid, bool>();
        var storedItems = new Dictionary<EntityUid, Dictionary<string, EntityUid>>();
        var contents = new Dictionary<BaseContainer, EntityUid[]>();
        var selectedModule = borg.Comp.SelectedModule;
        var oldMax = borg.Comp.MaxModules;
        var oldWhitelist = borg.Comp.ModuleWhitelist;
        var destination = _transform.TryGetMapOrGridCoordinates(borg.Owner, out var coordinates) ? coordinates : (EntityCoordinates?) null;
        var modified = false;
        var committed = false;
        try
        {
            foreach (var prototype in modules)
            {
                var module = Spawn(prototype);
                newModules.Add(module);
                if (!_borgModuleQuery.HasComp(module) || !_container.CanInsert(module, borg.Comp.ModuleContainer, assumeEmpty: true))
                    return false;
            }

            modified = true;
            _borg.UnselectModule(borg.AsNullable());
            foreach (var module in oldModules)
            {
                if (_borgModuleQuery.TryComp(module, out var comp))
                    originals[module] = comp.DefaultModule;
                if (!_itemModuleQuery.TryComp(module, out var itemModule) ||
                    !_container.TryGetContainer(module, itemModule.HoldingContainer, out var holding))
                    continue;
                storedItems[module] = new Dictionary<string, EntityUid>(itemModule.StoredItems);
                contents.TryAdd(holding, holding.ContainedEntities.ToArray());
                foreach (var tool in holding.ContainedEntities)
                {
                    if (_storageQuery.TryComp(tool, out var storage))
                        contents.TryAdd(storage.Container, storage.Container.ContainedEntities.ToArray());
                    if (_ballisticAmmoQuery.TryComp(tool, out var ammo))
                        contents.TryAdd(ammo.Container, ammo.Container.ContainedEntities.ToArray());
                    if (_itemSlotsQuery.TryComp(tool, out var slots))
                    {
                        foreach (var slot in slots.Slots.Values)
                        {
                            if (!slot.Locked && slot.ContainerSlot is { } container)
                                contents.TryAdd(container, container.ContainedEntities.ToArray());
                        }
                    }
                }
            }

            foreach (var module in oldModules)
            {
                if (_borgModuleQuery.TryComp(module, out var comp))
                    _borg.SetBorgModuleDefault((module, comp), false);
                _borg.UninstallModule(borg.AsNullable(), module);
                if (!_container.Remove(module, borg.Comp.ModuleContainer, force: true))
                    return false;
            }
            _borg.SetMaxModules(borg, modules.Count);
            _borg.SetModuleWhitelist(borg, whitelist);
            foreach (var module in newModules)
            {
                _borg.InsertModule(borg, module);
                if (!borg.Comp.ModuleContainer.ContainedEntities.Contains(module) || TerminatingOrDeleted(module) ||
                    EntityManager.IsQueuedForDeletion(module) ||
                    (borg.Comp.Active && Comp<BorgModuleComponent>(module).InstalledEntity != borg.Owner))
                    return false;
            }

            foreach (var container in contents.Keys)
            {
                if (oldModules.Contains(container.Owner))
                    continue;
                _container.EmptyContainer(container, force: true, destination: destination);
                if (container.ContainedEntities.Count != 0)
                    return false;
            }
            if (beforeCommit != null && !beforeCommit())
                return false;

            committed = true;
            foreach (var module in newModules)
                _borg.SetBorgModuleDefault((module, Comp<BorgModuleComponent>(module)), true);
            foreach (var module in oldModules)
                QueueDel(module);
            return true;
        }
        catch (Exception e)
        {
            Log.Error($"Failed to replace modules on {ToPrettyString(borg.Owner)}: {e}");
            return false;
        }
        finally
        {
            if (!committed)
            {
                foreach (var module in newModules)
                {
                    if (TerminatingOrDeleted(module))
                        continue;

                    if (_borgModuleQuery.TryComp(module, out var comp))
                        _borg.SetBorgModuleDefault((module, comp), false);
                    if (!TerminatingOrDeleted(borg.Owner) && borg.Comp.ModuleContainer.ContainedEntities.Contains(module))
                        _container.Remove(module, borg.Comp.ModuleContainer, force: true);
                    QueueDel(module);
                }

                if (modified && !TerminatingOrDeleted(borg.Owner))
                {
                    _borg.SetMaxModules(borg, oldMax);
                    _borg.SetModuleWhitelist(borg, oldWhitelist);
                    foreach (var (container, items) in contents)
                    {
                        if (TerminatingOrDeleted(container.Owner))
                            continue;

                        foreach (var item in items)
                        {
                            if (TerminatingOrDeleted(item) || EntityManager.IsQueuedForDeletion(item))
                                continue;

                            if (!container.ContainedEntities.Contains(item) && !_container.Insert(item, container, force: true))
                                _borg.SetActive(borg, false);
                        }
                    }
                    foreach (var (module, items) in storedItems)
                    {
                        if (!TerminatingOrDeleted(module) && _itemModuleQuery.TryComp(module, out var itemModule))
                            _borg.RestoreModuleItems((module, itemModule), items);
                    }

                    foreach (var module in oldModules)
                    {
                        if (TerminatingOrDeleted(module) || EntityManager.IsQueuedForDeletion(module))
                            continue;

                        if (!borg.Comp.ModuleContainer.ContainedEntities.Contains(module) &&
                            !_container.Insert(module, borg.Comp.ModuleContainer, force: true))
                            _borg.SetActive(borg, false);
                        if (_borgModuleQuery.TryComp(module, out var comp) && originals.TryGetValue(module, out var original))
                            _borg.SetBorgModuleDefault((module, comp), original);
                    }
                    if (borg.Comp.Active)
                    {
                        foreach (var module in oldModules)
                        {
                            if (!TerminatingOrDeleted(module) && _borgModuleQuery.TryComp(module, out var comp))
                                _borg.InstallModule(borg.AsNullable(), (module, comp));
                        }
                    }
                    if (selectedModule is { } selected && !TerminatingOrDeleted(selected) && borg.Comp.Active)
                        _borg.SelectModule(borg.AsNullable(), selected);
                }
            }
        }
    }
}
