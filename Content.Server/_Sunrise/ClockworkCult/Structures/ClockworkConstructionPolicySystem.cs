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
/// Ограничивает культовое строительство станционными областями и возможностями строителя.
/// Область определяется сохранённой разметкой грида или пространственным сектором.
/// </summary>
public sealed partial class ClockworkConstructionPolicySystem : EntitySystem
{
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
        }
    }

    /// <summary>
    /// Проверяет фактическое место маяка, не резервируя область и не расходуя материалы.
    /// </summary>
    public bool CanPlaceBeacon(EntityCoordinates location, EntityUid user, out LocId? failure, bool quiet = false)
    {
        return CanPlaceBeacon(location, user, out failure, quiet, null);
    }

    private bool CanPlaceBeacon(EntityCoordinates location, EntityUid user, out LocId? failure,
        bool quiet, RadialConstructionSystem.ConstructionReservation? ownReservation)
    {
        failure = null;
        if (!TryGetArea(location, out var station, out var area))
            failure = "clockwork-beacon-invalid-area";
        else if (!IsAreaFree(location))
            failure = "clockwork-beacon-area-occupied";
        else
        {
            foreach (var pending in _construction.Reservations)
            {
                if (pending == ownReservation || pending.ConstructionId != "SunriseHeraldsBeacon")
                    continue;
                if (TryGetArea(pending.Location, out var otherStation, out var otherArea) &&
                    station == otherStation && area == otherArea)
                {
                    failure = "clockwork-beacon-area-reserved";
                    break;
                }
            }
        }
        if (!quiet && failure is { } reason)
            _popup.PopupEntity(Loc.GetString(reason), user, user);
        return failure == null;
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

        area = GetAreaId(gridUid.Value, location);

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
