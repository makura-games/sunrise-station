using System.Numerics;
using Content.Shared._Sunrise.Photography;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics;

// ReSharper disable once CheckNamespace
namespace Content.Shared.Silicons.StationAi;

public sealed partial class StationAiVisionSystem
{
    // GetView применяет те же проверки питания, крепления, принадлежности и стен,
    // что и обзор ИИ. Сразу после выполнения доступны результаты каждого источника.
    public bool TryGetPhotoView(EntityUid viewer, EntityUid grid, Vector2 center, Angle angle,
        HashSet<Vector2i> visible, out EntityUid source)
    {
        source = default;
        visible.Clear();
        if (!TryComp<MapGridComponent>(grid, out var mapGrid) || mapGrid.TileSize != 1 ||
            !TryComp<BroadphaseComponent>(grid, out var broadphase))
            return false;

        var tile = _maps.WorldToTile(grid, mapGrid, center);
        var bounds = new Box2Rotated(new Box2(center, center).Enlarged(PhotoSnapshot.CaptureSide / 2f), angle, center);
        GetView((grid, broadphase, mapGrid), bounds, visible, viewer: viewer);
        if (!visible.Contains(tile))
            return false;

        var best = float.PositiveInfinity;
        for (var i = 0; i < _job.Data.Count; i++)
        {
            var seed = _job.Data[i];
            if (TerminatingOrDeleted(seed.Owner) || EntityManager.IsQueuedForDeletion(seed.Owner))
                continue;

            if (seed.Comp.Occluded)
            {
                if (_job.Vis1[i].GetValueOrDefault(tile) == 0)
                    continue;
            }
            else
            {
                // Источники без препятствий не заполняют Vis1. Проверяем их круг отдельно.
                var single = _job;
                _singleTiles.Clear();
                single.VisibleTiles = _singleTiles;
                single.Execute(i);
                if (!_singleTiles.Contains(tile))
                    continue;
            }

            var distance = Vector2.DistanceSquared(center, _xforms.GetWorldPosition(seed.Owner));
            if (distance > best || distance == best && seed.Owner.CompareTo(source) >= 0)
                continue;

            source = seed.Owner;
            best = distance;
        }

        return source.IsValid();
    }
}
