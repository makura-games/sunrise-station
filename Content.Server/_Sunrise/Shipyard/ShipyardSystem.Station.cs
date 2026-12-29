using System.Numerics;
using Content.Shared._Sunrise.Shipyard.Components;
using Content.Shared.Station.Components;
using Robust.Shared.Map.Components;

namespace Content.Server._Sunrise.Shipyard;

public sealed partial class ShipyardSystem
{
    // Станционные гриды и расстояния до их границ без учёта купленных шаттлов.
    private HashSet<EntityUid> GetPurchasedShuttleGrids()
    {
        var shuttles = new HashSet<EntityUid>();
        var query = EntityQueryEnumerator<ShipyardConsoleComponent>();
        while (query.MoveNext(out _, out var console))
        {
            if (console.CurrentShuttle is { } shuttle)
                shuttles.Add(shuttle);
        }
        return shuttles;
    }

    private bool TryGetMainStationGrid(EntityUid station, EntityUid excludedGrid, out Entity<MapGridComponent> mainGrid)
    {
        mainGrid = default;
        if (!TryComp<StationDataComponent>(station, out var data))
            return false;

        var purchasedShuttles = GetPurchasedShuttleGrids();
        var largestSize = -1f;
        foreach (var uid in data.Grids)
        {
            if (uid == excludedGrid || purchasedShuttles.Contains(uid) || !TryComp<MapGridComponent>(uid, out var grid))
                continue;

            var size = grid.LocalAABB.Size.LengthSquared();
            if (size <= largestSize)
                continue;

            largestSize = size;
            mainGrid = (uid, grid);
        }
        return largestSize >= 0;
    }

    private bool TryGetShuttleStationDistance(EntityUid shuttle, EntityUid station, out float distance)
    {
        distance = 0;
        if (!TryGetMainStationGrid(station, shuttle, out var grid) ||
            Transform(grid.Owner).MapID != Transform(shuttle).MapID)
            return false;

        var localPosition = Vector2.Transform(_transform.GetWorldPosition(shuttle),
            _transform.GetInvWorldMatrix(Transform(grid.Owner)));
        distance = Vector2.Distance(localPosition, grid.Comp.LocalAABB.ClosestPoint(localPosition));
        return true;
    }
}
