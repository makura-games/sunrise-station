using System.Numerics;
using Content.Server.Pinpointer;
using Content.Server.Station.Systems;
using Content.Shared.Pinpointer;
using Content.Shared.Station.Components;
using Robust.Shared.Map;
using Robust.Shared.Timing;

namespace Content.Server._Sunrise.MapMarkers;

/// <summary>
/// Показывает отмеченные сущности на картах станции: настенных, ручных, в мониторе экипажа и в КПК.
/// </summary>
/// <remarks>
/// Обычный маяк карты виден только на своей сетке, а цель за бортом стоит на другой.
/// Поэтому метка записывается прямо в <see cref="NavMapComponent.Beacons"/> сеток станции.
/// </remarks>
public sealed partial class MapMarkerSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    [Dependency] private EntityQuery<StationMemberComponent> _memberQuery = default!;

    private static readonly TimeSpan UpdateInterval = TimeSpan.FromSeconds(2);

    /// <summary>
    /// Насколько цель должна сместиться, чтобы карту отправили клиентам заново.
    /// </summary>
    private const float MoveTolerance = 1f;

    private TimeSpan _nextUpdate;

    public override void Initialize()
    {
        base.Initialize();

        // При этих событиях карта станции собирается заново и теряет чужие метки.
        SubscribeLocalEvent<StationGridAddedEvent>(OnStationGridAdded, after: new[] { typeof(NavMapSystem) });
        SubscribeLocalEvent<GridSplitEvent>(OnGridSplit, after: new[] { typeof(NavMapSystem) });

        SubscribeLocalEvent<MapMarkerComponent, ComponentShutdown>(OnMarkerShutdown);
    }

    private void OnStationGridAdded(StationGridAddedEvent args)
    {
        RefreshAll();
    }

    private void OnGridSplit(ref GridSplitEvent args)
    {
        RefreshAll();
    }

    private void OnMarkerShutdown(Entity<MapMarkerComponent> ent, ref ComponentShutdown args)
    {
        var netEntity = GetNetEntity(ent);
        var maps = AllEntityQuery<NavMapComponent>();
        while (maps.MoveNext(out var gridUid, out var navMap))
        {
            if (navMap.Beacons.Remove(netEntity))
                Dirty(gridUid, navMap);
        }
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        if (_timing.CurTime < _nextUpdate)
            return;

        // Двигаются и цели, и сами станции: редкий опрос дешевле события на каждый шаг.
        _nextUpdate = _timing.CurTime + UpdateInterval;
        RefreshAll();
    }

    /// <summary>
    /// Показывает сущность на картах станции, стоящей на той же карте мира.
    /// </summary>
    /// <remarks>Повторный вызов меняет подпись и цвет.</remarks>
    public void SetMarker(EntityUid uid, string text, Color color)
    {
        if (TerminatingOrDeleted(uid))
            return;

        var marker = EnsureComp<MapMarkerComponent>(uid);
        marker.Text = text;
        marker.Color = color;

        Refresh((uid, marker, Transform(uid)));
    }

    /// <summary>
    /// Убирает сущность со всех карт.
    /// </summary>
    public void RemoveMarker(EntityUid uid)
    {
        RemComp<MapMarkerComponent>(uid);
    }

    private void RefreshAll()
    {
        var markers = EntityQueryEnumerator<MapMarkerComponent, TransformComponent>();
        while (markers.MoveNext(out var uid, out var marker, out var xform))
        {
            Refresh((uid, marker, xform));
        }
    }

    private void Refresh(Entity<MapMarkerComponent, TransformComponent> ent)
    {
        var (uid, marker, xform) = ent;
        var netEntity = GetNetEntity(uid);
        var worldPosition = _transform.GetWorldPosition(xform);

        var maps = AllEntityQuery<NavMapComponent, TransformComponent>();
        while (maps.MoveNext(out var gridUid, out var navMap, out var gridXform))
        {
            if (xform.MapID == MapId.Nullspace || gridXform.MapID != xform.MapID || !_memberQuery.HasComp(gridUid))
            {
                if (navMap.Beacons.Remove(netEntity))
                    Dirty(gridUid, navMap);

                continue;
            }

            var position = Vector2.Transform(worldPosition, _transform.GetInvWorldMatrix(gridXform));

            if (navMap.Beacons.TryGetValue(netEntity, out var beacon)
                && beacon.Text == marker.Text
                && beacon.Color == marker.Color
                && Vector2.DistanceSquared(beacon.Position, position) < MoveTolerance * MoveTolerance)
            {
                continue;
            }

            navMap.Beacons[netEntity] = new SharedNavMapSystem.NavMapBeacon(
                netEntity,
                marker.Color,
                marker.Text,
                position);
            Dirty(gridUid, navMap);
        }
    }
}
