using System.Linq;
using Content.Shared.Decals;
using Content.Shared.Light.Components;
using System.Numerics;
using Content.Shared._Sunrise.Photography;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;

namespace Content.Server._Sunrise.Photography;

public sealed partial class PhotoSceneBuilder
{
    private bool TryCollectTiles(SceneContext scene, int maxCandidates)
    {
        var intersecting = new List<Entity<MapGridComponent>>();
        _map.FindGridsIntersecting(scene.Origin.MapId, scene.Bounds, ref intersecting, approx: true);
        if (intersecting.Count > maxCandidates)
            return false;

        // Проверяем свет в центральной области кадра. Кольцо вокруг неё
        // нужно для краёв спрайтов, сглаживания и освещения.
        for (var y = -PhotoSnapshot.Side / 2; y <= PhotoSnapshot.Side / 2; y++)
        for (var x = -PhotoSnapshot.Side / 2; x <= PhotoSnapshot.Side / 2; x++)
        {
            var point = scene.Camera.World(new Vector2(x, y));
            if (scene.Ai != null || _visibility.Visible(scene.Origin, new MapCoordinates(point, scene.Origin.MapId), range: scene.FrameRange))
                scene.HasLight = true;
        }

        foreach (var grid in intersecting)
        {
            if (grid.Comp.TileSize != 1 || grid.Owner == scene.Map || scene.Ai != null && grid.Owner != scene.Ai.Grid)
                continue;

            var localCenter = Vector2.Transform(scene.Camera.Center, _transform.GetInvWorldMatrix(grid.Owner));
            var start = new Vector2i((int) MathF.Floor(localCenter.X) - PhotoSnapshot.Side / 2, (int) MathF.Floor(localCenter.Y) - PhotoSnapshot.Side / 2);
            var offset = _transform.ToMapCoordinates(new EntityCoordinates(grid.Owner, (Vector2) start));
            var gridRotation = _transform.GetWorldRotation(grid.Owner);
            var rotation = gridRotation - scene.Camera.Angle;
            var space = new GridSpace(scene.Grids.Count, start);
            scene.Spaces.Add(grid.Owner, space);
            scene.Grids.Add(new PhotoGrid(scene.Camera.Local(offset.Position) + new Vector2(PhotoSnapshot.HalfSide), (float) rotation.Theta));

            var extent = rotation.RotateVec(Vector2.UnitX);
            var projected = MathF.Abs(extent.X) + MathF.Abs(extent.Y);
            const float half = PhotoSnapshot.CaptureSide / 2f;
            var tileEnumerator = _map.GetTilesIntersecting(grid.Owner, grid.Comp, scene.Bounds);
            while (tileEnumerator.MoveNext(out var tile))
            {
                var cell = tile.GridIndices;
                var point = _transform.ToMapCoordinates(new EntityCoordinates(grid.Owner, (Vector2) cell + new Vector2(0.5f)));
                // Проверяем пересечение по осям обеих систем, включая частичные тайлы повёрнутых гридов.
                var fromCenter = Vector2.Abs((Vector2) cell + new Vector2(0.5f) - localCenter);
                var relative = Vector2.Abs(scene.Camera.Local(point.Position));
                if (MathF.Max(relative.X, relative.Y) >= half + projected * 0.5f - 0.0001f ||
                    MathF.Max(fromCenter.X, fromCenter.Y) >= half * projected + 0.5f - 0.0001f ||
                    scene.Ai != null && !scene.Ai.Tiles.Contains(cell))
                    continue;

                bool lit;
                if (scene.Ai != null)
                    lit = _visibility.IsLit(point);
                else if (!_visibility.GeometryVisible(scene.Origin, point, gridRotation, scene.CaptureRange, null, out lit))
                    continue;

                scene.VisibleTiles.Add((grid.Owner, cell));
                if (lit)
                    scene.LitTiles.Add((grid.Owner, cell));
                else
                    scene.DimFloors.Add((grid.Owner, cell));
                AddTile(grid, cell, space, scene.Tiles);
                if (scene.Tiles.Count > scene.MaxLayers)
                    return false;
            }
        }

        return true;
    }

    private bool TryCollectDecals(SceneContext scene)
    {
        var markings = new List<(DecalIndex Index, Decal Decal)>();
        foreach (var (gridId, space) in scene.Spaces)
        {
            var localBounds = _transform.GetInvWorldMatrix(gridId).TransformBox(scene.Bounds);
            markings.Clear();
            foreach (var (index, decal) in _decals.GetDecalsIntersecting(gridId, localBounds.Translated(new Vector2(-0.5f))))
            {
                var point = decal.Coordinates + new Vector2(0.5f);
                var cell = new Vector2i((int) MathF.Floor(point.X), (int) MathF.Floor(point.Y));
                // Постоянная разметка следует за видимым полом даже в полумраке.
                // Для смываемых следов и закрытых граней сохраняем проверку освещения.
                if (!scene.LitTiles.Contains((gridId, cell)) && (decal.Cleanable || !scene.DimFloors.Contains((gridId, cell))))
                    continue;

                markings.Add((index, decal));
                if (scene.Tiles.Count + scene.Layers.Count + scene.Decals.Count + markings.Count > scene.MaxLayers)
                    return false;
            }

            // DecalOverlay разрешает равные ZIndex по чанку и ID. В реплее границы
            // чанков смещаются, а клиент выдаёт ID в обратном порядке.
            foreach (var (_, decal) in markings.OrderBy(d => d.Decal.ZIndex)
                         .ThenBy(d => d.Index.Chunk.X)
                         .ThenBy(d => d.Index.Chunk.Y)
                         .ThenBy(d => d.Index.Id))
            {
                var copy = decal.WithCoordinates(decal.Coordinates - (Vector2) space.Start);
                copy.ZIndex = scene.Decals.Count;
                scene.Decals.Add(new PhotoDecal(space.Index, copy));
            }
        }

        return true;
    }

    private void AddTile(Entity<MapGridComponent> grid, Vector2i cell, GridSpace space, List<PhotoTile> tiles)
    {
        var tile = _map.GetTileRef(grid.Owner, grid.Comp, cell).Tile;
        if (tile.IsEmpty)
            return;
        var roof = CompOrNull<ImplicitRoofComponent>(grid.Owner)?.Color;
        if (roof == null && TryComp<RoofComponent>(grid.Owner, out var explicitRoof))
            roof = _roofs.GetColor((grid.Owner, grid.Comp, explicitRoof), cell);
        var local = cell - space.Start;
        tiles.Add(new PhotoTile(_tiles[tile.TypeId].ID, local,
            tile.Variant, tile.RotationMirroring, roof, space.Index));
    }
}
