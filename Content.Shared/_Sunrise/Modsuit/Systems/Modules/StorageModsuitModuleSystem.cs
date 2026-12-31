using Content.Shared._Sunrise.Modsuit.Components.Modules;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Storage;
using Content.Shared.Storage.EntitySystems;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Timing;

namespace Content.Shared._Sunrise.Modsuit.Systems.Modules;

/// <summary>
/// Расширяет сетку хранилища костюма, пока модуль установлен.
/// </summary>
public sealed partial class StorageModsuitModuleSystem : EntitySystem
{
    [Dependency] private SharedStorageSystem _storage = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private ItemSlotsSystem _itemSlots = default!;
    [Dependency] private SharedModsuitSystem _modsuit = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private IGameTiming _timing = default!;

    [Dependency] private EntityQuery<StorageComponent> _storageQuery;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<StorageModsuitModuleComponent, ModsuitModuleInstallAttemptEvent>(OnInstallAttempt);
        SubscribeLocalEvent<StorageModsuitModuleComponent, ModsuitModuleInstalledEvent>(OnInstalled);
        SubscribeLocalEvent<StorageModsuitModuleComponent, ModsuitModuleRemovedEvent>(OnRemoved);
        SubscribeLocalEvent<StorageModsuitModuleComponent, EntInsertedIntoContainerMessage>(OnSocketInserted);
        SubscribeLocalEvent<StorageModsuitModuleComponent, EntRemovedFromContainerMessage>(OnSocketRemoved);
    }

    private void OnSocketInserted(Entity<StorageModsuitModuleComponent> ent, ref EntInsertedIntoContainerMessage args)
    {
        if (_timing.ApplyingState ||
            ent.Comp.RowsWithCore <= 0 ||
            !IsSocketContainer(ent, args.Container.ID) ||
            !_modsuit.TryGetModsuit(ent.Owner, out var modsuit))
            return;

        AddRows(modsuit.Value.Owner, ent.Comp.RowsWithCore);
    }

    private void OnSocketRemoved(Entity<StorageModsuitModuleComponent> ent, ref EntRemovedFromContainerMessage args)
    {
        if (_timing.ApplyingState ||
            ent.Comp.RowsWithCore <= 0 ||
            !IsSocketContainer(ent, args.Container.ID) ||
            !_modsuit.TryGetModsuit(ent.Owner, out var modsuit))
            return;

        if (_storageQuery.TryComp(modsuit.Value, out var storage))
        {
            var coordinates = _transform.GetMoverCoordinates(modsuit.Value);
            _containers.EmptyContainer(storage.Container, force: true, destination: coordinates);
        }

        AddRows(modsuit.Value.Owner, -ent.Comp.RowsWithCore);
    }

    private void OnInstallAttempt(Entity<StorageModsuitModuleComponent> ent, ref ModsuitModuleInstallAttemptEvent args)
    {
        if (_storageQuery.TryComp(args.Modsuit, out var storage) && storage.Grid.Count > 0)
            return;

        args.Cancelled = true;
        args.Reason = "modsuit-storage-missing";
    }

    private void OnInstalled(Entity<StorageModsuitModuleComponent> ent, ref ModsuitModuleInstalledEvent args)
    {
        var rows = ent.Comp.Rows;
        if (IsSocketFilled(ent))
            rows += ent.Comp.RowsWithCore;

        AddRows(args.Modsuit, rows);
    }

    private void OnRemoved(Entity<StorageModsuitModuleComponent> ent, ref ModsuitModuleRemovedEvent args)
    {
        var rows = ent.Comp.Rows;
        if (IsSocketFilled(ent))
            rows += ent.Comp.RowsWithCore;

        AddRows(args.Modsuit, -rows);
    }

    private bool IsSocketFilled(Entity<StorageModsuitModuleComponent> ent)
    {
        return TryComp<SocketModsuitModuleComponent>(ent, out var socket) &&
               _itemSlots.GetItemOrNull(ent.Owner, socket.SlotId) != null;
    }

    private bool IsSocketContainer(Entity<StorageModsuitModuleComponent> ent, string containerId)
    {
        return TryComp<SocketModsuitModuleComponent>(ent, out var socket) &&
               socket.SlotId == containerId;
    }

    /// <summary>
    /// Меняет высоту последнего блока сетки: у хранилищ костюмов он всегда нижний.
    /// </summary>
    private void AddRows(EntityUid modsuit, int rows)
    {
        if (!_storageQuery.TryComp(modsuit, out var storage) || storage.Grid.Count == 0)
            return;

        var grid = new List<Box2i>(storage.Grid);
        var last = grid[^1];
        last.Top += rows;
        grid[^1] = last;

        _storage.SetGrid((modsuit, storage), grid);
    }
}
