using Content.Server._Sunrise.Modsuit.Components;
using Content.Shared._Sunrise.Modsuit;
using Content.Shared._Sunrise.Modsuit.Components;
using Content.Shared._Sunrise.Modsuit.Systems;
using Content.Shared.Popups;
using Content.Shared.Storage;
using Content.Shared.Storage.EntitySystems;
using Content.Shared.Whitelist;
using Robust.Server.Containers;
using Robust.Shared.Timing;

namespace Content.Server._Sunrise.Modsuit.Systems;

/// <summary>
/// Собирает руду под ногами владельца костюма и высыпает её по команде.
/// </summary>
public sealed partial class CollectorModsuitModuleSystem : EntitySystem
{
    [Dependency] private ContainerSystem _container = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private EntityWhitelistSystem _whitelist = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedModsuitSystem _modsuit = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedStorageSystem _storage = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    private readonly HashSet<EntityUid> _nearby = new();

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<CollectorModsuitModuleComponent, ModsuitModuleUsedEvent>(OnUsed);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var query = EntityQueryEnumerator<CollectorModsuitModuleComponent, ModsuitModuleComponent, StorageComponent>();
        while (query.MoveNext(out var uid, out var collector, out var module, out var storage))
        {
            if (_timing.CurTime < collector.NextScan)
                continue;

            collector.NextScan = _timing.CurTime + collector.ScanInterval;

            if (_modsuit.TryGetModsuit((uid, module), out var modsuit)
                && modsuit.Value.Comp.Wearer is { } wearer
                && _modsuit.IsModuleWorking(modsuit.Value, (uid, module)))
            {
                Collect((uid, collector, storage), wearer);
            }
        }
    }

    private void OnUsed(Entity<CollectorModsuitModuleComponent> ent, ref ModsuitModuleUsedEvent args)
    {
        if (!TryComp<StorageComponent>(ent, out var storage) || storage.Container.Count == 0)
        {
            _popup.PopupEntity(Loc.GetString("modsuit-collector-empty"), args.Wearer, args.Wearer);
            return;
        }

        var coordinates = _transform.GetMoverCoordinates(args.Wearer);
        _container.EmptyContainer(storage.Container, destination: coordinates);
        ent.Comp.DumpCoordinates = coordinates;
        args.Handled = true;
    }

    private void Collect(Entity<CollectorModsuitModuleComponent, StorageComponent> ent, EntityUid wearer)
    {
        if (ent.Comp1.DumpCoordinates is { } dump)
        {
            if (_transform.InRange(Transform(wearer).Coordinates, dump, ent.Comp1.DumpRadius))
                return;

            ent.Comp1.DumpCoordinates = null;
        }

        _nearby.Clear();
        _lookup.GetEntitiesInRange(wearer, ent.Comp1.Range, _nearby, LookupFlags.Dynamic | LookupFlags.Sundries);

        var playSound = true;

        foreach (var item in _nearby)
        {
            if (_whitelist.IsWhitelistPass(ent.Comp2.Whitelist, item)
                && _storage.Insert(ent, item, out _, storageComp: ent.Comp2, playSound: playSound))
            {
                playSound = false;
            }
        }
    }
}
