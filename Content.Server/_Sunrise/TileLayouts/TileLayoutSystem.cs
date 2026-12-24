using System.Diagnostics.CodeAnalysis;
using Content.Shared.Fluids.Components;
using Content.Shared.Light.EntitySystems;
using Content.Shared.Maps;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics.Components;
using Robust.Shared.Random;

namespace Content.Server._Sunrise.TileLayouts;

/// <summary>
/// Ставит постройки из <see cref="TileLayoutPrototype"/> на любую сетку: лагеря, арены, капсулы, обломки.
/// </summary>
public sealed partial class TileLayoutSystem : EntitySystem
{
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedRoofSystem _roof = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private TileSystem _tile = default!;

    [Dependency] private EntityQuery<PhysicsComponent> _physicsQuery = default!;
    [Dependency] private EntityQuery<PuddleComponent> _puddleQuery = default!;

    // Соседняя сетка вплотную к постройке ей не мешает.
    private const float EdgeTolerance = 0.1f;

    private List<Entity<MapGridComponent>> _grids = new();

    /// <summary>
    /// Ставит постройку, не проверяя место: для этого есть <see cref="TryFindObstacle"/>.
    /// При чётном размере центральным считается тайл правее и выше середины.
    /// </summary>
    /// <returns>Созданные сущности.</returns>
    public List<EntityUid> Place(Entity<MapGridComponent> grid, Vector2i centre, TileLayoutPrototype layout)
    {
        var spawned = new List<EntityUid>();
        if (!IsValid(layout, out var error))
        {
            Log.Error($"Tile layout {layout.ID} is broken: {error}.");
            return spawned;
        }

        // Сначала весь пол: на пустом месте сущность не закрепится.
        var tiles = new List<(Vector2i Index, Tile Tile)>();
        foreach (var (index, cell) in GetCells(layout, centre))
        {
            if (cell.Tile is { } tile)
                tiles.Add((index, _tile.GetVariantTile(ProtoMan.Index(tile), _random)));
        }

        _map.SetTiles(grid, tiles);

        foreach (var (index, cell) in GetCells(layout, centre))
        {
            if (cell.Roof)
                _roof.SetRoof((grid.Owner, grid.Comp, null), index, true);

            foreach (var entity in cell.Entities)
            {
                spawned.Add(SpawnAtPosition(entity, _map.GridTileToLocal(grid.Owner, grid.Comp, index)));
            }
        }

        return spawned;
    }

    /// <summary>
    /// Проверяет, что строки одной длины и каждый символ описан в легенде.
    /// </summary>
    public bool IsValid(TileLayoutPrototype layout, [NotNullWhen(false)] out string? error)
    {
        error = null;

        if (layout.Rows.Count == 0 || layout.Rows[0].Length == 0)
        {
            error = "it has no cells";
            return false;
        }

        if (layout.Legend.ContainsKey(TileLayoutPrototype.Untouched))
        {
            error = "a space means an untouched cell and cannot be in the legend";
            return false;
        }

        var width = layout.Rows[0].Length;
        for (var i = 0; i < layout.Rows.Count; i++)
        {
            var row = layout.Rows[i];
            if (row.Length != width)
            {
                error = $"row {i + 1} has {row.Length} cells, the first one has {width}";
                return false;
            }

            foreach (var symbol in row)
            {
                if (symbol == TileLayoutPrototype.Untouched || layout.Legend.ContainsKey(symbol))
                    continue;

                error = $"symbol '{symbol}' in row {i + 1} is not in the legend";
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// Размер исправной постройки в тайлах.
    /// </summary>
    public Vector2i GetSize(TileLayoutPrototype layout)
    {
        return new Vector2i(layout.Rows[0].Length, layout.Rows.Count);
    }

    private bool HasOtherGrids(Entity<MapGridComponent> grid, Box2 bounds)
    {
        if (Transform(grid).MapUid is not { } mapUid)
            return false;

        var (position, rotation) = _transform.GetWorldPositionRotation(grid.Owner);
        var worldBounds = new Box2Rotated(bounds.Translated(position), rotation, position);

        _grids.Clear();
        _map.FindGridsIntersecting(mapUid, worldBounds, ref _grids, includeMap: false);

        foreach (var other in _grids)
        {
            if (other.Owner != grid.Owner)
                return true;
        }

        return false;
    }

    private bool IsBlocked(Entity<MapGridComponent> grid, Vector2i index, TileLayoutCell cell)
    {
        if (cell.Tile == null && (!_map.TryGetTile(grid.Comp, index, out var tile) || tile.IsEmpty))
            return true;

        foreach (var uid in _map.GetAnchoredEntities(grid, index))
        {
            if (IsObstacle(uid))
                return true;
        }

        return false;
    }

    private bool IsObstacle(EntityUid uid)
    {
        // Кабели, трубы и лужи постройке не мешают, а стены, скалы и лава - да.
        return _physicsQuery.TryComp(uid, out var physics) && physics.CanCollide && !_puddleQuery.HasComp(uid);
    }

    private IEnumerable<(Vector2i Index, TileLayoutCell Cell)> GetCells(TileLayoutPrototype layout, Vector2i centre)
    {
        var size = GetSize(layout);
        var corner = GetCorner(centre, size);

        for (var row = 0; row < size.Y; row++)
        {
            for (var column = 0; column < size.X; column++)
            {
                var symbol = layout.Rows[row][column];
                if (symbol != TileLayoutPrototype.Untouched)
                    yield return (corner + new Vector2i(column, size.Y - 1 - row), layout.Legend[symbol]);
            }
        }
    }

    private static Vector2i GetCorner(Vector2i centre, Vector2i size)
    {
        return centre - size / 2;
    }
}
