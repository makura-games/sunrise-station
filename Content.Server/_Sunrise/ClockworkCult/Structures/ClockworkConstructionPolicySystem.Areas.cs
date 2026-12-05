using System.Numerics;
using Content.Server._Sunrise.ClockworkCult.GameRule;
using Content.Shared.GameTicking;
using Content.Shared.Warps;
using Robust.Server.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;

namespace Content.Server._Sunrise.ClockworkCult.Structures;

public sealed partial class ClockworkConstructionPolicySystem
{
    [Dependency] private ClockworkCultRuleSystem _rules = default!;

    private float SectorSize => MathF.Max(_rules.GetRule()?.ZoneSectorSize ?? ClockworkCultRuleComponent.DefaultZoneSectorSize, 0.01f);
    private readonly Dictionary<EntityUid, List<ClockworkArea>> _areas = new();

    private void InitializeAreas()
    {
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ => _areas.Clear());
        SubscribeLocalEvent<MapGridComponent, EntityTerminatingEvent>(OnAreaGridTerminating);
        SubscribeLocalEvent<GridSplitEvent>(OnAreaGridSplit);
    }

    private void OnAreaGridTerminating(Entity<MapGridComponent> ent, ref EntityTerminatingEvent args)
    {
        _areas.Remove(ent.Owner);
    }

    private void OnAreaGridSplit(ref GridSplitEvent args)
    {
        // Снимок старого грида не меняем. Новые гриды снимут разметку после переноса сущностей.
        foreach (var grid in args.NewGrids)
            _areas.Remove(grid);
    }

    /// <summary>
    /// Сохраняет непустую разметку после инициализации карты: удаление физических точек больше не меняет границы.
    /// Координаты и идентификаторы привязаны к гриду, а не к существованию исходного маяка.
    /// </summary>
    public IReadOnlyList<ClockworkArea> GetAreaSnapshot(EntityUid grid)
    {
        if (_areas.TryGetValue(grid, out var snapshot))
            return snapshot;

        snapshot = new List<ClockworkArea>();
        // При старте раунда карта ещё приостановлена, но её разметка уже доступна.
        var points = AllEntityQuery<WarpPointComponent, TransformComponent>();
        while (points.MoveNext(out var uid, out var point, out var xform))
        {
            if (point.Follow || point.Location == null || xform.GridUid != grid ||
                TerminatingOrDeleted(uid) || EntityManager.IsQueuedForDeletion(uid))
                continue;

            var local = _transform.WithEntityId(xform.Coordinates, grid).Position;
            snapshot.Add(new ClockworkArea($"{grid.Id}:area:{point.Location}", point.Location, local));
        }
        // До MapInit часть Location ещё не задана; раннее обращение не должно сохранять неполный снимок.
        if (snapshot.Count > 0 && _map.IsInitialized(Transform(grid).MapUid))
            _areas.Add(grid, snapshot);
        return snapshot;
    }

    private string GetAreaId(EntityUid grid, EntityCoordinates location)
    {
        var position = _transform.WithEntityId(location, grid).Position;
        var sectorSize = SectorSize;
        return GetNearestArea(grid, position)?.Id ?? $"{grid.Id}:sector:{MathF.Floor(position.X / sectorSize)}:{MathF.Floor(position.Y / sectorSize)}";
    }

    /// <summary>Возвращает имя той же области, которая используется политикой размещения маяков.</summary>
    public string GetAreaName(EntityCoordinates location)
    {
        if (!TryGetArea(location, out _, out _) || _transform.GetGrid(location) is not { } grid)
            return Loc.GetString("clockwork-location-unknown");

        var position = _transform.WithEntityId(location, grid).Position;
        var sectorSize = SectorSize;
        return GetNearestArea(grid, position)?.Name ?? Loc.GetString("clockwork-beacon-sector",
            ("x", (int) MathF.Floor(position.X / sectorSize)),
            ("y", (int) MathF.Floor(position.Y / sectorSize)));
    }

    private ClockworkArea? GetNearestArea(EntityUid grid, Vector2 position)
    {
        var snapshot = GetAreaSnapshot(grid);
        ClockworkArea? nearest = null;
        var distance = float.PositiveInfinity;
        foreach (var point in snapshot)
        {
            var candidate = Vector2.DistanceSquared(point.LocalPosition, position);
            if (candidate >= distance)
                continue;
            distance = candidate;
            nearest = point;
        }

        return nearest;
    }

    /// <summary>
    /// Неизменяемая точка разметки станционной области в локальных координатах грида.
    /// </summary>
    public sealed record ClockworkArea(string Id, string Name, Vector2 LocalPosition);
}
