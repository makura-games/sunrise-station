using Content.Shared.Inventory;
using Content.Shared.Maps;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Systems;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;

namespace Content.Shared._Sunrise.Xenobiology;

/// <summary>
/// Учитывает плитку под центром персонажа при пересчёте скорости ходьбы и бега.
/// </summary>
public sealed partial class SlimeFloorSystem : EntitySystem
{
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private TurfSystem _turf = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private MovementSpeedModifierSystem _movement = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private SharedContainerSystem _containers = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<MovementSpeedModifierComponent, MoveEvent>(OnMove);
        SubscribeLocalEvent<MovementSpeedModifierComponent, RefreshMovementSpeedModifiersEvent>(OnRefreshSpeed);
        SubscribeLocalEvent<TileChangedEvent>(OnTileChanged);
        SubscribeLocalEvent<SlimeRedGelCoatedComponent, ComponentStartup>(OnCoated);
    }

    private void OnMove(Entity<MovementSpeedModifierComponent> ent, ref MoveEvent args)
    {
        if (args.OnlyRotation || TerminatingOrDeleted(ent.Owner))
            return;

        if (!args.ParentChanged)
        {
            if (!TryComp<MapGridComponent>(args.NewPosition.EntityId, out var grid))
                return;

            var uid = args.NewPosition.EntityId;
            var from = _map.LocalToTile(uid, grid, args.OldPosition);
            var to = _map.LocalToTile(uid, grid, args.NewPosition);
            if (from == to || Modifier(_map.GetTileRef(uid, grid, from).Tile) == Modifier(_map.GetTileRef(uid, grid, to).Tile))
                return;
        }

        _movement.RefreshMovementSpeedModifiers(ent.Owner);
    }

    private void OnTileChanged(ref TileChangedEvent args)
    {
        foreach (var change in args.Changes)
        {
            if (Modifier(change.OldTile) == Modifier(change.NewTile))
                continue;

            var tile = _map.GetTileRef(args.Entity, change.GridIndices);
            foreach (var uid in _lookup.GetEntitiesInTile(tile, LookupFlags.Dynamic | LookupFlags.Sundries))
                _movement.RefreshMovementSpeedModifiers(uid);
        }
    }

    private void OnCoated(Entity<SlimeRedGelCoatedComponent> ent, ref ComponentStartup args)
    {
        if (_containers.TryGetContainingContainer((ent.Owner, null, null), out var container))
            _movement.RefreshMovementSpeedModifiers(container.Owner);
    }

    private void OnRefreshSpeed(Entity<MovementSpeedModifierComponent> ent, RefreshMovementSpeedModifiersEvent args)
    {
        var transform = Transform(ent.Owner);
        if (!TryComp<MapGridComponent>(transform.GridUid, out var grid) ||
            !_map.TryGetTileRef(transform.GridUid.Value, grid, transform.Coordinates, out var tile))
            return;

        var modifier = Modifier(tile.Tile);
        if (modifier < 1f && HasComp<InventoryComponent>(ent.Owner))
        {
            var slots = _inventory.GetSlotEnumerator(ent.Owner, SlotFlags.WITHOUT_POCKET);
            while (slots.NextItem(out var item, out _))
            {
                if (HasComp<SlimeRedGelCoatedComponent>(item))
                    return;
            }
        }

        args.ModifySpeed(modifier);
    }

    private float Modifier(Tile tile) => _turf.GetContentTileDefinition(tile).ID switch
    {
        "SunriseFloorBluespace" => 1.25f,
        "FloorSepia" => 0.45f,
        _ => 1f,
    };
}
