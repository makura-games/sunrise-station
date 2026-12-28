using System.Linq;
using Content.Server.Station.Systems;
using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared._Sunrise.Disguise;
using Content.Shared._Sunrise.RadialConstruction;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Localization;
using Content.Shared.Popups;

namespace Content.Server._Sunrise.ClockworkCult.Structures;

/// <summary>
/// Ограничивает культовое строительство расстоянием между маяками и возможностями строителя.
/// </summary>
public sealed partial class ClockworkConstructionPolicySystem : EntitySystem
{
    private const float MinimumBeaconDistance = 15f;

    [Dependency] private StationSystem _station = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private DisguiseSystem _disguise = default!;
    [Dependency] private RadialConstructionSystem _construction = default!;
    [Dependency] private SharedPopupSystem _popup = default!;

    public override void Initialize()
    {
        SubscribeLocalEvent<RadialConstructionAttemptEvent>(OnConstructionAttempt);
        InitializeAreas();
    }

    private void OnConstructionAttempt(ref RadialConstructionAttemptEvent args)
    {
        if (args.Cancelled)
            return;

        if (args.Recipe?.BlockCogscarabBuilder == true && HasComp<CogscarabComponent>(args.User))
            args.Cancelled = true;

        if (args.Recipe?.RequiresFreeClockworkArea != true)
            return;

        if (!CanPlaceBeacon(args.Location, args.User, out var failure, true, args.Reservation))
        {
            args.Cancelled = true;
            args.Failure = failure;
            if (failure?.Id is "clockwork-beacon-too-close" or "clockwork-beacon-nearby-construction")
                args.FailureArgs = [("distance", (int)MinimumBeaconDistance)];
        }
    }

    /// <summary>
    /// Проверяет фактическое место маяка, не резервируя место и не расходуя материалы.
    /// </summary>
    public bool CanPlaceBeacon(EntityCoordinates location, EntityUid user, out LocId? failure, bool quiet = false)
    {
        return CanPlaceBeacon(location, user, out failure, quiet, null);
    }

    private bool CanPlaceBeacon(EntityCoordinates location,
        EntityUid user,
        out LocId? failure,
        bool quiet,
        RadialConstructionSystem.ConstructionReservation? ownReservation)
    {
        failure = null;
        if (!IsStationFloor(location))
            failure = "clockwork-beacon-invalid-area";
        else if (!IsBeaconDistanceFree(location))
            failure = "clockwork-beacon-too-close";
        else
        {
            foreach (var pending in _construction.Reservations)
            {
                if (pending == ownReservation ||
                    !_construction.GetRecipes(pending.ConstructionId).Any(recipe => recipe.RequiresFreeClockworkArea))
                    continue;
                if (AreBeaconsTooClose(location, pending.Location))
                {
                    failure = "clockwork-beacon-nearby-construction";
                    break;
                }
            }
        }

        if (!quiet && failure is { } reason)
            _popup.PopupEntity(Loc.GetString(reason, ("distance", (int)MinimumBeaconDistance)), user, user);
        return failure == null;
    }

    private bool IsStationFloor(EntityCoordinates location)
    {
        var gridUid = _transform.GetGrid(location);
        return gridUid != null && TryComp<MapGridComponent>(gridUid, out var grid) &&
               _station.GetOwningStation(gridUid) is { } owner &&
               _rules.IsTargetStation(owner) &&
               !_map.GetTileRef(gridUid.Value, grid, location).Tile.IsEmpty;
    }

    public bool TryGetArea(EntityCoordinates location, out EntityUid station, out string area)
    {
        station = default;
        area = string.Empty;
        var gridUid = _transform.GetGrid(location);
        if (gridUid == null || !TryComp<MapGridComponent>(gridUid, out var grid) ||
            _station.GetOwningStation(gridUid) is not { } owner ||
            !_rules.IsTargetStation(owner) ||
            _map.GetTileRef(gridUid.Value, grid, location).Tile.IsEmpty)
            return false;

        area = GetAreaId(gridUid.Value, location);

        station = owner;
        return !string.IsNullOrEmpty(area);
    }

    public bool IsActiveBeacon(EntityUid uid)
    {
        return !TerminatingOrDeleted(uid) && !EntityManager.IsQueuedForDeletion(uid) &&
               Transform(uid).Anchored && !_disguise.IsDisguised(uid) &&
               IsBeaconDistanceFree(Transform(uid).Coordinates, uid);
    }

    private bool IsBeaconDistanceFree(EntityCoordinates location, EntityUid? ownBeacon = null)
    {
        if (!IsStationFloor(location))
            return false;

        var beacons = EntityQueryEnumerator<HeraldsBeaconComponent, TransformComponent>();
        while (beacons.MoveNext(out var uid, out _, out var xform))
        {
            // При слишком близком административном спавне приоритет у первого маяка.
            if (uid == ownBeacon || (ownBeacon != null && uid.Id > ownBeacon.Value.Id) ||
                !xform.Anchored || _disguise.IsDisguised(uid) || TerminatingOrDeleted(uid) ||
                EntityManager.IsQueuedForDeletion(uid))
                continue;
            if (IsStationFloor(xform.Coordinates) && AreBeaconsTooClose(location, xform.Coordinates))
                return false;
        }

        return true;
    }

    private bool AreBeaconsTooClose(EntityCoordinates first, EntityCoordinates second)
    {
        var firstMap = _transform.ToMapCoordinates(first);
        var secondMap = _transform.ToMapCoordinates(second);
        return firstMap.MapId == secondMap.MapId &&
               (firstMap.Position - secondMap.Position).LengthSquared() < MinimumBeaconDistance * MinimumBeaconDistance;
    }
}
