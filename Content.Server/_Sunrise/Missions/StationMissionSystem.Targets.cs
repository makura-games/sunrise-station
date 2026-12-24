using Content.Server._Sunrise.Missions.Components;
using Content.Server._Sunrise.Planets;
using Content.Server._Sunrise.Planets.Components;
using Robust.Shared.Map;

namespace Content.Server._Sunrise.Missions;

public sealed partial class StationMissionSystem
{
    // Цели идущей миссии: появление, метки на картах, участники поблизости и уборка в конце.

    /// <summary>
    /// Наименьшее расстояние между метками одной миссии. Соседним целям хватает одной подписи на карте.
    /// </summary>
    private const float MarkerSpacing = 10f;

    private readonly List<MapCoordinates> _marked = new();

    private void InitializeTargets()
    {
        SubscribeLocalEvent<MissionTargetComponent, ComponentShutdown>(OnTargetShutdown);
        SubscribeLocalEvent<ActiveStationMissionComponent, ComponentShutdown>(OnMissionShutdown);
    }

    private void OnTargetShutdown(Entity<MissionTargetComponent> ent, ref ComponentShutdown args)
    {
        if (_activeQuery.TryComp(ent.Comp.Station, out var active))
            active.Targets.Remove(ent);
    }

    private void OnMissionShutdown(Entity<ActiveStationMissionComponent> ent, ref ComponentShutdown args)
    {
        // Каждая цель сама вычёркивает себя из списка, поэтому обход идёт с конца.
        var targets = ent.Comp.Targets;
        for (var i = targets.Count - 1; i >= 0; i--)
        {
            ReleaseTarget(targets[i]);
        }
    }

    /// <summary>
    /// Засчитывает цель миссии. Для чужих, уже засчитанных и оставшихся от прошлых миссий целей ничего не делает.
    /// </summary>
    public void CompleteTarget(EntityUid target)
    {
        if (!_targetQuery.TryComp(target, out var comp)
            || comp.Completed
            || !_activeQuery.TryComp(comp.Station, out var active))
        {
            return;
        }

        comp.Completed = true;
        active.Completed++;

        HideMarker((target, comp));
        RefreshConsoles(comp.Station);
    }

    /// <summary>
    /// Записывает в участники миссии тех, кто выполнил цель, даже если рядом с ней их уже нет.
    /// </summary>
    public void AddParticipants(EntityUid target, List<EntityUid> mobs)
    {
        if (!_targetQuery.TryComp(target, out var comp) || !_activeQuery.TryComp(comp.Station, out var active))
            return;

        foreach (var mob in mobs)
        {
            AddParticipant(active, mob);
        }
    }

    private bool TryStart(
        Entity<StationMissionsComponent> station,
        Entity<PlanetComponent> planet,
        StationMissionOffer offer)
    {
        var mission = ProtoMan.Index(offer.Mission);
        var sites = new List<StationMissionSite>();
        var spawned = new List<EntityUid>();
        var targets = new List<(EntityUid Uid, StationMissionTargetEntry Entry)>();

        foreach (var site in offer.Sites)
        {
            if (!TrySpawnSite(planet, site, sites, out var poi))
                continue;

            sites.Add(site with { Tile = poi.Tile, Info = GetSiteInfo(station, planet, poi.Tile) });
            foreach (var uid in poi.Entities)
            {
                spawned.Add(uid);
                CollectTargets(uid, site.Entry, targets);
            }
        }

        var required = mission.RequiredTargets ?? targets.Count;
        if (targets.Count == 0 || targets.Count < required)
        {
            Log.Error($"Station mission {mission.ID} got {targets.Count} targets, but needs {required}.");
            foreach (var uid in spawned)
            {
                QueueDel(uid);
            }

            return false;
        }

        var active = EnsureComp<ActiveStationMissionComponent>(station);
        active.Mission = mission.ID;
        active.Sites = sites;
        active.Required = required;
        active.EndTime = _timing.CurTime + mission.TimeLimit;

        foreach (var (uid, entry) in targets)
        {
            var target = EnsureComp<MissionTargetComponent>(uid);
            target.Station = station;
            target.Entry = entry;
            target.Marker = Loc.GetString(entry.Marker);
            active.Targets.Add(uid);
        }

        UpdateMarkers((station, station.Comp, active));
        return true;
    }

    /// <summary>
    /// Ставит точку интереса на обещанное место, а если его уже заняли - на другое подходящее.
    /// </summary>
    private bool TrySpawnSite(
        Entity<PlanetComponent> planet,
        StationMissionSite site,
        List<StationMissionSite> taken,
        out PlanetPoi poi)
    {
        if (_poi.TrySpawnPoi(planet, site.Entry.Poi, site.Tile, out poi))
            return true;

        return TryFindSite(planet, site.Entry, taken, out var tile)
               && _poi.TrySpawnPoi(planet, site.Entry.Poi, tile, out poi);
    }

    /// <summary>
    /// Находит цели среди самой сущности и всего, что лежит у неё внутри: пострадавшие ждут в капсулах.
    /// </summary>
    private void CollectTargets(
        EntityUid uid,
        StationMissionTargetEntry entry,
        List<(EntityUid Uid, StationMissionTargetEntry Entry)> targets)
    {
        if (TerminatingOrDeleted(uid))
            return;

        if (HasCondition(uid))
            targets.Add((uid, entry));

        var children = Transform(uid).ChildEnumerator;
        while (children.MoveNext(out var child))
        {
            CollectTargets(child, entry, targets);
        }
    }

    private bool HasCondition(EntityUid uid)
    {
        return HasComp<MissionTargetDestroyedComponent>(uid)
               || HasComp<MissionTargetDeliveredComponent>(uid)
               || HasComp<MissionTargetActivatedComponent>(uid)
               || HasComp<MissionTargetVentTappedComponent>(uid);
    }

    /// <summary>
    /// Отпускает цель, когда миссия закончилась. Выполненные и постоянные остаются в мире, временные исчезают.
    /// </summary>
    private void ReleaseTarget(EntityUid uid)
    {
        if (TerminatingOrDeleted(uid) || !_targetQuery.TryComp(uid, out var target))
            return;

        HideMarker((uid, target));
        RemComp<MissionTargetComponent>(uid);

        if (target.Entry.Temporary && !target.Completed)
            QueueDel(uid);
    }

    private int CountRemaining(ActiveStationMissionComponent active)
    {
        var count = 0;
        foreach (var uid in active.Targets)
        {
            if (!_targetQuery.Comp(uid).Completed)
                count++;
        }

        return count;
    }

    private bool IsNearTarget(ActiveStationMissionComponent active, TransformComponent xform, float range)
    {
        var position = _transform.GetMapCoordinates(xform);
        foreach (var uid in active.Targets)
        {
            if (!_targetQuery.Comp(uid).Completed && _transform.GetMapCoordinates(uid).InRange(position, range))
                return true;
        }

        return false;
    }

    private void UpdateMarkers(Entity<StationMissionsComponent, ActiveStationMissionComponent> station)
    {
        _marked.Clear();
        foreach (var uid in station.Comp2.Targets)
        {
            var target = _targetQuery.Comp(uid);
            if (target.Completed)
                continue;

            var position = _transform.GetMapCoordinates(uid);
            if (IsMarkedNearby(position))
            {
                HideMarker((uid, target));
                continue;
            }

            _marked.Add(position);

            // Найденную жилу могла уже отметить другая система, вторая подпись не нужна.
            if (!_markerQuery.HasComp(uid))
                _markers.SetMarker(uid, target.Marker, station.Comp1.Color);
        }
    }

    private bool IsMarkedNearby(MapCoordinates position)
    {
        foreach (var marked in _marked)
        {
            if (marked.InRange(position, MarkerSpacing))
                return true;
        }

        return false;
    }

    private void HideMarker(Entity<MissionTargetComponent> target)
    {
        if (_markerQuery.TryComp(target, out var marker) && marker.Text == target.Comp.Marker)
            _markers.RemoveMarker(target);
    }
}
