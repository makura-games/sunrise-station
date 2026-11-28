using Content.Server.Station.Systems;
using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared._Sunrise.Disguise;
using Content.Shared._Sunrise.RadialConstruction;
using Content.Shared.Warps;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;

namespace Content.Server._Sunrise.ClockworkCult.Structures;

/// <summary>
/// Ограничивает культовое строительство станционными областями и возможностями строителя.
/// Область определяется ближайшей именованной неподвижной точкой на том же гриде станции.
/// </summary>
public sealed partial class ClockworkConstructionPolicySystem : EntitySystem
{
    [Dependency] private StationSystem _station = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private DisguiseSystem _disguise = default!;
    [Dependency] private RadialConstructionSystem _construction = default!;

    public override void Initialize()
    {
        SubscribeLocalEvent<RadialConstructionAttemptEvent>(OnConstructionAttempt);
    }

    private void OnConstructionAttempt(ref RadialConstructionAttemptEvent args)
    {
        if (args.Cancelled)
            return;

        if (args.ConstructionId == "SunriseCogscarabFabricator" && HasComp<CogscarabComponent>(args.User))
            args.Cancelled = true;

        if (args.ConstructionId != "SunriseHeraldsBeacon")
            return;

        if (!TryGetArea(args.Location, out var station, out var area) || !IsAreaFree(args.Location))
        {
            args.Cancelled = true;
            return;
        }

        foreach (var pending in _construction.Reservations)
        {
            if (pending == args.Reservation || pending.ConstructionId != args.ConstructionId)
                continue;
            if (TryGetArea(pending.Location, out var otherStation, out var otherArea) &&
                station == otherStation && area == otherArea)
                args.Cancelled = true;
        }
    }

    public bool TryGetArea(EntityCoordinates location, out EntityUid station, out string area)
    {
        station = default;
        area = string.Empty;
        var gridUid = _transform.GetGrid(location);
        if (gridUid == null || !TryComp<MapGridComponent>(gridUid, out var grid) ||
            _station.GetOwningStation(gridUid) is not { } owner ||
            _map.GetTileRef(gridUid.Value, grid, location).Tile.IsEmpty)
            return false;

        var position = _transform.ToMapCoordinates(location).Position;
        var distance = float.PositiveInfinity;
        var points = EntityQueryEnumerator<WarpPointComponent, TransformComponent>();
        while (points.MoveNext(out var uid, out var point, out var xform))
        {
            if (point.Follow || point.Location == null || xform.GridUid != gridUid || TerminatingOrDeleted(uid))
                continue;
            var candidate = (_transform.GetWorldPosition(uid) - position).LengthSquared();
            if (candidate >= distance)
                continue;
            distance = candidate;
            area = point.Location;
        }

        station = owner;
        return !string.IsNullOrEmpty(area);
    }

    public bool IsActiveBeacon(EntityUid uid)
    {
        return !TerminatingOrDeleted(uid) && !EntityManager.IsQueuedForDeletion(uid) &&
            Transform(uid).Anchored && !_disguise.IsDisguised(uid) &&
            IsAreaFree(Transform(uid).Coordinates, uid);
    }

    private bool IsAreaFree(EntityCoordinates location, EntityUid? ownBeacon = null)
    {
        if (!TryGetArea(location, out var station, out var area))
            return false;

        var beacons = EntityQueryEnumerator<HeraldsBeaconComponent, TransformComponent>();
        while (beacons.MoveNext(out var uid, out _, out var xform))
        {
            // При дублирующем административном спавне работает только первый маяк области.
            if (uid == ownBeacon || (ownBeacon != null && uid.Id > ownBeacon.Value.Id) ||
                !xform.Anchored || _disguise.IsDisguised(uid) || TerminatingOrDeleted(uid) ||
                EntityManager.IsQueuedForDeletion(uid))
                continue;
            if (TryGetArea(xform.Coordinates, out var otherStation, out var otherArea) &&
                station == otherStation && area == otherArea)
                return false;
        }
        return true;
    }
}
