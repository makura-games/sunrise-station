using System.Numerics;
using System.Linq;
using Content.Server._Sunrise.Storyteller.Components;
using Content.Shared._Sunrise.ClockworkCult;
using Content.Shared.Station.Components;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;

namespace Content.Server._Sunrise.ClockworkCult.GameRule;

public sealed partial class ClockworkCultRuleSystem
{
    /// <summary>
    /// Проверяет попадание в радиус ритуала в мировых единицах, включая его границу.
    /// Координаты на разных картах не принадлежат одной ритуальной зоне.
    /// </summary>
    public bool IsInRitualZone(EntityCoordinates zone, EntityCoordinates target, ClockworkCultRuleComponent? rule = null)
    {
        rule ??= GetRule();
        if (rule == null || !zone.IsValid(EntityManager) || !target.IsValid(EntityManager))
            return false;

        var zoneMap = _transform.ToMapCoordinates(zone);
        var targetMap = _transform.ToMapCoordinates(target);
        var radius = MathF.Max(0f, rule.RitualZoneRadius);
        return zoneMap.MapId == targetMap.MapId &&
               Vector2.DistanceSquared(zoneMap.Position, targetMap.Position) <= radius * radius;
    }

    /// <summary>
    /// Проверяет сохранённую область грида. Отсутствие пригодного пола и препятствия не уничтожают зону:
    /// для утраты необходимо удаление грида либо отсутствие любых его тайлов в радиусе ритуала.
    /// </summary>
    public bool IsRitualZoneAvailable(EntityCoordinates coords, ClockworkCultRuleComponent? rule = null)
    {
        var gridUid = coords.EntityId;
        if (TerminatingOrDeleted(gridUid) || EntityManager.IsQueuedForDeletion(gridUid) ||
            !_gridQuery.TryGetComponent(gridUid, out var grid))
            return false;

        rule ??= GetRule();
        if (rule == null)
            return false;
        var radius = MathF.Max(0f, rule.RitualZoneRadius);
        var extent = (int) MathF.Ceiling(radius / grid.TileSize) + 1;
        var center = _maps.CoordinatesToTile(gridUid, grid, coords);
        for (var x = -extent; x <= extent; x++)
        for (var y = -extent; y <= extent; y++)
        {
            var indices = center + new Vector2i(x, y);
            var tileCenter = _maps.GridTileToLocal(gridUid, grid, indices).Position;
            if (Vector2.DistanceSquared(tileCenter, coords.Position) <= radius * radius &&
                !_maps.GetTileRef(gridUid, grid, indices).Tile.IsEmpty)
                return true;
        }
        return false;
    }

    /// <summary>
    /// Заменяет утраченные зоны и временные сектора при появлении именованных отсеков.
    /// Если подходящих мест пока нет, сохраняет запись для повторной попытки.
    /// </summary>
    public void RefreshRitualZones(ClockworkCultRuleComponent rule)
    {
        if (rule.Stage is not (ClockworkCultStage.DemandsPower or ClockworkCultStage.NeedHeart))
            return;

        List<(string Name, EntityCoordinates Coords)>? candidates = null;
        List<(string Name, EntityCoordinates Coords)>? namedCandidates = null;
        for (var i = 0; i < rule.RitualZones.Count; i++)
        {
            var oldZone = rule.RitualZones[i];
            var available = IsRitualZoneAvailable(oldZone.Coords, rule);
            var sector = rule.RitualSectorCandidates.Contains(oldZone);
            if (sector)
                namedCandidates ??= GetRitualZoneCandidates(rule, namedOnly: true);
            var upgradeSector = sector && namedCandidates is { Count: > 0 };
            if (!upgradeSector && available)
                continue;

            var replacements = upgradeSector
                ? namedCandidates!
                : candidates ??= GetRitualZoneCandidates(rule);
            foreach (var candidate in replacements)
            {
                if (rule.RitualZones.Any(z => z.Name == candidate.Name && IsRitualZoneAvailable(z.Coords, rule)))
                    continue;

                rule.RitualZones[i] = candidate;
                NotifyCultists(Loc.GetString(upgradeSector ? "clockwork-ritual-zone-refined" : "clockwork-ritual-zone-replaced",
                    ("old", oldZone.Name), ("new", candidate.Name)));
                break;
            }
        }
    }

    /// <summary>
    /// Возвращает <see langword="true"/>, если станция является допустимой целью культа:
    /// при наличии основных станций (<see cref="MainStationComponent"/>) допускаются только они,
    /// иначе (тестовые карты/арены) допускается любая станция.
    /// </summary>
    public bool IsTargetStation(EntityUid station)
    {
        var hasMainStation = false;
        var mainStations = EntityQueryEnumerator<StationDataComponent, MainStationComponent>();
        while (mainStations.MoveNext(out var uid, out var data, out _))
        {
            if (uid == station)
                return true;

            foreach (var gridUid in data.Grids)
            {
                if (!TerminatingOrDeleted(gridUid) && !EntityManager.IsQueuedForDeletion(gridUid) &&
                    _gridQuery.HasComponent(gridUid))
                {
                    hasMainStation = true;
                    break;
                }
            }
        }

        return !hasMainStation;
    }

    /// <summary>
    /// Собирает валидные гриды целевых станций культа: предпочитает основные станции (<see cref="MainStationComponent"/>),
    /// а при отсутствии их гридов (тестовые карты или полное уничтожение) откатывается к остальным станциям.
    /// </summary>
    public void CollectStationGrids(HashSet<EntityUid> grids, HashSet<EntityUid>? mainGrids = null)
    {
        var mainStations = EntityQueryEnumerator<StationDataComponent, MainStationComponent>();
        while (mainStations.MoveNext(out _, out var station, out _))
            CollectGridsFromStation(station, grids, mainGrids);

        if (grids.Count > 0)
            return;

        var fallbackStations = EntityQueryEnumerator<StationDataComponent>();
        while (fallbackStations.MoveNext(out _, out var station))
            CollectGridsFromStation(station, grids, mainGrids);
    }

    private void CollectGridsFromStation(
        StationDataComponent station,
        HashSet<EntityUid> grids,
        HashSet<EntityUid>? mainGrids)
    {
        EntityUid? largest = null;
        var largestCount = -1;
        foreach (var uid in station.Grids)
        {
            if (TerminatingOrDeleted(uid) || EntityManager.IsQueuedForDeletion(uid) ||
                !_gridQuery.TryGetComponent(uid, out var grid))
                continue;

            grids.Add(uid);
            if (mainGrids == null)
                continue;

            var count = _maps.GetFilledTileCount((uid, grid));
            if (count <= largestCount)
                continue;

            largest = uid;
            largestCount = count;
        }

        if (largest != null && mainGrids != null)
            mainGrids.Add(largest.Value);
    }

    private List<(string Name, EntityCoordinates Coords)> GetRitualZoneCandidates(
        ClockworkCultRuleComponent rule, bool namedOnly = false)
    {
        var grids = new HashSet<EntityUid>();
        var mainGrids = new HashSet<EntityUid>();
        CollectStationGrids(grids, mainGrids);

        var candidates = new List<(string Name, EntityCoordinates Coords, bool Main, bool Named, bool Safe)>();
        foreach (var uid in grids)
        {
            var grid = _gridQuery.GetComponent(uid);
            var areas = _beaconPolicy.GetAreaSnapshot(uid);
            var previousCount = candidates.Count;
            foreach (var area in areas)
                AddCandidate(Loc.GetString(area.Name), new EntityCoordinates(uid, area.LocalPosition), named: true);

            // После распила точки снимка могут остаться за пределами тайлов старого грида.
            // Если разметка не дала мест, ищем по одному пригодному месту в пространственных секторах.
            if (namedOnly || candidates.Count != previousCount)
                continue;
            var sectors = new HashSet<Vector2i>();
            var tiles = _maps.GetAllTiles(uid, grid);
            while (tiles.MoveNext(out var tile))
            {
                var coords = _maps.GridTileToLocal(uid, grid, tile.Value.GridIndices);
                var sector = new Vector2i((int) MathF.Floor(coords.X / MathF.Max(rule.ZoneSectorSize, 0.01f)), (int) MathF.Floor(coords.Y / MathF.Max(rule.ZoneSectorSize, 0.01f)));
                if (sectors.Contains(sector))
                    continue;
                var name = Loc.GetString("clockwork-ritual-sector", ("x", sector.X), ("y", sector.Y));
                if (AddCandidate(name, coords, named: false))
                {
                    sectors.Add(sector);
                    rule.RitualSectorCandidates.Add((name, coords));
                }
            }
        }

        _random.Shuffle(candidates);
        return candidates
            .OrderByDescending(c => c.Main)
            .ThenByDescending(c => c.Named)
            .ThenByDescending(c => c.Safe)
            .Select(c => (c.Name, c.Coords))
            .ToList();

        bool AddCandidate(string name, EntityCoordinates coords, bool named)
        {
            var grid = _gridQuery.GetComponent(coords.EntityId);
            var xform = Transform(coords.EntityId);
            var origin = _maps.CoordinatesToTile(coords.EntityId, grid, coords);
            if (IsEmptyOrSpaceTile(coords.EntityId, grid, xform.MapUid, origin) ||
                !HasSolid3x3Near(coords.EntityId, grid, xform.MapUid, origin))
                return false;
            var safe = _atmosphere.GetTileMixture(coords.EntityId, xform.MapUid, origin)?.Pressure >= rule.MinimumRitualPressure;
            candidates.Add((name, coords, mainGrids.Contains(coords.EntityId), named, safe));
            return true;
        }
    }
}
