using Content.Shared._Sunrise.Modsuit.Components.Modules;
using Content.Shared.Storage;
using Content.Shared.Storage.EntitySystems;

namespace Content.Shared._Sunrise.Modsuit.Systems.Modules;

/// <summary>
/// Расширяет сетку хранилища костюма, пока модуль установлен.
/// </summary>
public sealed partial class StorageModsuitModuleSystem : EntitySystem
{
    [Dependency] private SharedStorageSystem _storage = default!;

    [Dependency] private EntityQuery<StorageComponent> _storageQuery;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<StorageModsuitModuleComponent, ModsuitModuleInstallAttemptEvent>(OnInstallAttempt);
        SubscribeLocalEvent<StorageModsuitModuleComponent, ModsuitModuleInstalledEvent>(OnInstalled);
        SubscribeLocalEvent<StorageModsuitModuleComponent, ModsuitModuleRemovedEvent>(OnRemoved);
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
        AddRows(args.Modsuit, ent.Comp.Rows);
    }

    private void OnRemoved(Entity<StorageModsuitModuleComponent> ent, ref ModsuitModuleRemovedEvent args)
    {
        AddRows(args.Modsuit, -ent.Comp.Rows);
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
