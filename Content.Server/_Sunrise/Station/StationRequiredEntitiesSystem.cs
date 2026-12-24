using Content.Server.Station.Events;
using Content.Shared.Maps;
using Content.Shared.Physics;
using Content.Shared.Station.Components;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;

namespace Content.Server._Sunrise.Station;

/// <summary>
/// Дополняет карту новой станции тем, что перечислено в <see cref="StationRequiredEntitiesComponent"/>.
/// </summary>
public sealed partial class StationRequiredEntitiesSystem : EntitySystem
{
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private TurfSystem _turf = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<StationRequiredEntitiesComponent, StationPostInitEvent>(OnStationPostInit);
    }

    private void OnStationPostInit(Entity<StationRequiredEntitiesComponent> ent, ref StationPostInitEvent args)
    {
        var present = FindPresent(ent.Comp, args.Station.Comp);

        foreach (var (prototype, landmark) in ent.Comp.Landmarks)
        {
            if (present[prototype].Count == 0 && !TryPlace(prototype, present[landmark]))
                Log.Error($"{ToPrettyString(ent)} has no {prototype} and no free place for it next to {landmark}.");
        }
    }

    /// <summary>
    /// Собирает за один проход всё, что стоит на станции и упомянуто в компоненте.
    /// </summary>
    private Dictionary<EntProtoId, List<EntityUid>> FindPresent(
        StationRequiredEntitiesComponent comp,
        StationDataComponent station)
    {
        var present = new Dictionary<EntProtoId, List<EntityUid>>();
        foreach (var (prototype, landmark) in comp.Landmarks)
        {
            present.TryAdd(prototype, new List<EntityUid>());
            present.TryAdd(landmark, new List<EntityUid>());
        }

        // Карта в лобби стоит на паузе, поэтому обычный перечислитель сущностей ничего бы на ней не нашёл.
        foreach (var grid in station.Grids)
        {
            var children = Transform(grid).ChildEnumerator;
            while (children.MoveNext(out var child))
            {
                if (Prototype(child) is { } prototype && present.TryGetValue(prototype.ID, out var found))
                    found.Add(child);
            }
        }

        return present;
    }

    private bool TryPlace(EntProtoId prototype, List<EntityUid> landmarks)
    {
        landmarks.Sort();

        foreach (var landmark in landmarks)
        {
            if (TryPlace(prototype, landmark))
                return true;
        }

        return false;
    }

    /// <summary>
    /// Ставит сущность сбоку от ориентира или за ним. Место перед ним остаётся тем, кто им пользуется.
    /// </summary>
    private bool TryPlace(EntProtoId prototype, EntityUid landmark)
    {
        var xform = Transform(landmark);
        if (xform.GridUid is not { } gridUid || !TryComp<MapGridComponent>(gridUid, out var grid))
            return false;

        var origin = _map.TileIndicesFor(gridUid, grid, xform.Coordinates);
        var front = xform.LocalRotation.GetCardinalDir();
        var side = front.GetClockwise90Degrees();

        foreach (var direction in new[] { side, side.GetOpposite(), front.GetOpposite() })
        {
            if (!_map.TryGetTileRef(gridUid, grid, origin + direction.ToIntVec(), out var tile) ||
                tile.Tile.IsEmpty ||
                _turf.IsTileBlocked(tile, CollisionGroup.MobMask))
            {
                continue;
            }

            SpawnAttachedTo(
                prototype,
                _map.GridTileToLocal(gridUid, grid, tile.GridIndices),
                rotation: xform.LocalRotation);
            return true;
        }

        return false;
    }
}
