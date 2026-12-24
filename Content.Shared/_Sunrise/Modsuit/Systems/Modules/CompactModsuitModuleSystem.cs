using Content.Shared._Sunrise.Modsuit.Components.Modules;
using Content.Shared.Item;
using Content.Shared.Storage;
using Content.Shared.Storage.EntitySystems;

namespace Content.Shared._Sunrise.Modsuit.Systems.Modules;

/// <summary>
/// Уменьшает размер блока управления и его хранилища, пока модуль установлен.
/// </summary>
public sealed partial class CompactModsuitModuleSystem : EntitySystem
{
    [Dependency] private SharedItemSystem _item = default!;
    [Dependency] private SharedStorageSystem _storage = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<CompactModsuitModuleComponent, ModsuitModuleInstallAttemptEvent>(OnInstallAttempt);
        SubscribeLocalEvent<CompactModsuitModuleComponent, ModsuitModuleInstalledEvent>(OnInstalled);
        SubscribeLocalEvent<CompactModsuitModuleComponent, ModsuitModuleRemovedEvent>(OnRemoved);
    }

    private void OnInstallAttempt(Entity<CompactModsuitModuleComponent> ent, ref ModsuitModuleInstallAttemptEvent args)
    {
        // Иначе в сжатом хранилище остались бы вещи, которые в него уже не помещаются.
        if (!TryComp<StorageComponent>(args.Modsuit, out var storage) || storage.StoredItems.Count == 0)
            return;

        args.Cancelled = true;
        args.Reason = "modsuit-compact-not-empty";
    }

    private void OnInstalled(Entity<CompactModsuitModuleComponent> ent, ref ModsuitModuleInstalledEvent args)
    {
        ent.Comp.OriginalSize = CompOrNull<ItemComponent>(args.Modsuit)?.Size;
        ent.Comp.OriginalMaxItemSize = CompOrNull<StorageComponent>(args.Modsuit)?.MaxItemSize;
        Dirty(ent);

        _item.SetSize(args.Modsuit, ent.Comp.Size);
        _storage.SetMaxItemSize(args.Modsuit.Owner, ent.Comp.MaxItemSize);
    }

    private void OnRemoved(Entity<CompactModsuitModuleComponent> ent, ref ModsuitModuleRemovedEvent args)
    {
        if (ent.Comp.OriginalSize is { } size)
            _item.SetSize(args.Modsuit, size);

        _storage.SetMaxItemSize(args.Modsuit.Owner, ent.Comp.OriginalMaxItemSize);
    }
}
