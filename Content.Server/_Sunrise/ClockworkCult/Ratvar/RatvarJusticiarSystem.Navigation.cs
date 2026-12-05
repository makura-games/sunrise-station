using System.Numerics;
using Content.Server.Station.Systems;
using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared.Station.Components;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;

namespace Content.Server._Sunrise.ClockworkCult.Ratvar;

public sealed partial class RatvarJusticiarSystem
{
    [Dependency] private StationSystem _station = default!;

    private bool TryGetRatvarCenter(EntityUid uid, TransformComponent xform, RatvarJusticiarComponent comp, out Vector2 center)
    {
        center = default;
        if (comp.NavigationGrid is not { } gridUid || TerminatingOrDeleted(gridUid) ||
            !_gridQuery.TryComp(gridUid, out _) || !_xformQuery.TryComp(gridUid, out var support) || support.MapID != xform.MapID)
        {
            comp.NavigationGrid = null;
            if (_timing.CurTime < comp.NextNavigationSearch)
                return false;
            comp.NextNavigationSearch = _timing.CurTime + comp.NavigationSearchInterval;
            var station = _station.GetOwningStation(uid);
            EntityUid? selected = null;
            var largest = -1f;
            if (station is { } stationUid && TryComp<StationDataComponent>(stationUid, out var data))
            {
                foreach (var candidate in data.Grids)
                {
                    if (TerminatingOrDeleted(candidate) || !_gridQuery.TryComp(candidate, out var grid) ||
                        !_xformQuery.TryComp(candidate, out var candidateXform) || candidateXform.MapID != xform.MapID)
                        continue;
                    var area = grid.LocalAABB.Width * grid.LocalAABB.Height;
                    if (area <= largest)
                        continue;
                    selected = candidate;
                    largest = area;
                }
            }
            selected ??= xform.GridUid;
            if (selected == null)
            {
                var nearest = float.MaxValue;
                var grids = EntityQueryEnumerator<MapGridComponent, TransformComponent>();
                while (grids.MoveNext(out var candidate, out var grid, out var gridXform))
                {
                    if (gridXform.MapID != xform.MapID || grid.LocalAABB.IsEmpty() || TerminatingOrDeleted(candidate))
                        continue;
                    var pos = _transform.ToMapCoordinates(new EntityCoordinates(candidate, grid.LocalAABB.Center)).Position;
                    var distance = Vector2.DistanceSquared(pos, _transform.GetWorldPosition(xform));
                    if (distance >= nearest)
                        continue;
                    nearest = distance;
                    selected = candidate;
                }
            }
            if (selected is not { } chosen || !_gridQuery.TryComp(chosen, out var chosenGrid))
                return false;
            comp.NavigationGrid = gridUid = chosen;
            comp.NavigationCenter = chosenGrid.LocalAABB.Center;
            comp.NavigationState = RatvarNavigationState.ApproachingCenter;
        }
        // Локальная опора следует движению, повороту и изменению геометрии грида.
        comp.NavigationCenter = _gridQuery.GetComponent(gridUid).LocalAABB.Center;
        center = _transform.ToMapCoordinates(new EntityCoordinates(gridUid, comp.NavigationCenter)).Position;
        return float.IsFinite(center.X) && float.IsFinite(center.Y);
    }

    private Vector2 GetRatvarNavigationDirection(EntityUid uid, TransformComponent xform, Vector2 current, RatvarJusticiarComponent comp)
    {
        if (!TryGetRatvarCenter(uid, xform, comp, out var center))
            return Vector2.Zero;
        var delta = center - _transform.GetWorldPosition(xform);
        var distance = delta.Length();
        if (distance > comp.WanderRadius)
            comp.NavigationState = RatvarNavigationState.Returning;
        if (comp.NavigationState == RatvarNavigationState.ApproachingCenter && distance <= comp.CenterArrivalRadius ||
            comp.NavigationState == RatvarNavigationState.Returning && distance <= comp.ReturnArrivalRadius)
            comp.NavigationState = RatvarNavigationState.Wandering;
        if (comp.NavigationState != RatvarNavigationState.Wandering)
            return distance > 0.001f ? delta / distance : Vector2.Zero;
        if (_timing.CurTime < comp.NextDirectionChange)
            return comp.DesiredDirection;
        comp.NextDirectionChange = _timing.CurTime + TimeSpan.FromSeconds(comp.DirectionChangeInterval.TotalSeconds *
            _random.NextFloat(comp.DirectionIntervalMinMultiplier, comp.DirectionIntervalMaxMultiplier));
        var angle = current.LengthSquared() < 0.01f ? (float) _random.NextAngle().Theta :
            MathF.Atan2(current.Y, current.X) + _random.NextFloat(-comp.MaxRandomTurn, comp.MaxRandomTurn);
        return new Vector2(MathF.Cos(angle), MathF.Sin(angle));
    }
}

