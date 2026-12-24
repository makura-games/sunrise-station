using Content.Server.Parallax;
using Content.Shared.Mobs.Components;
using Content.Shared.Parallax.Biomes;
using Content.Shared.Physics;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics;

namespace Content.Server._Sunrise.TileLayouts;

// Постройки, которые игрок разворачивает там, где стоит: рельеф под ними можно убрать, а люди остаются внутри.
public sealed partial class TileLayoutSystem
{
    [Dependency] private BiomeSystem _biome = default!;

    [Dependency] private EntityQuery<BiomeComponent> _biomeQuery = default!;
    [Dependency] private EntityQuery<FixturesComponent> _fixturesQuery = default!;
    [Dependency] private EntityQuery<MobStateComponent> _mobQuery = default!;

    private readonly HashSet<EntityUid> _bodies = new();

    /// <summary>
    /// Ищет, что мешает поставить постройку. Не считает помехой скалы и лаву биома там, где у постройки свой пол,
    /// и тех, кто стоит на проходимых клетках.
    /// </summary>
    public bool TryFindObstacle(
        Entity<MapGridComponent> grid,
        Vector2i centre,
        TileLayoutPrototype layout,
        out TileLayoutObstacle obstacle)
    {
        if (HasOtherGrids(grid, GetBounds(layout, centre).Enlarged(-EdgeTolerance)))
        {
            obstacle = new TileLayoutObstacle(TileLayoutObstacleKind.Grid, centre);
            return true;
        }

        foreach (var (index, cell) in GetCells(layout, centre))
        {
            if (GetObstacle(grid, index, cell) is not { } kind)
                continue;

            obstacle = new TileLayoutObstacle(kind, index);
            return true;
        }

        obstacle = default;
        return false;
    }

    /// <summary>
    /// Убирает скалы и лаву биома с клеток, где у постройки свой пол. Обратно они не появятся.
    /// </summary>
    public void ClearTerrain(Entity<MapGridComponent> grid, Vector2i centre, TileLayoutPrototype layout)
    {
        if (!_biomeQuery.TryComp(grid, out var biome))
            return;

        foreach (var (index, cell) in GetCells(layout, centre))
        {
            if (cell.Tile != null)
                _biome.ReserveArea((grid.Owner, biome, grid.Comp), index, 0);
        }
    }

    /// <summary>
    /// Клетки, которые после постройки станут непроходимыми.
    /// </summary>
    public IEnumerable<Vector2i> GetSolidTiles(TileLayoutPrototype layout, Vector2i centre)
    {
        foreach (var (index, cell) in GetCells(layout, centre))
        {
            if (IsSolid(cell))
                yield return index;
        }
    }

    /// <summary>
    /// Прямоугольник, который займёт постройка, в координатах сетки.
    /// </summary>
    public Box2 GetBounds(TileLayoutPrototype layout, Vector2i centre)
    {
        var size = GetSize(layout);
        var corner = GetCorner(centre, size);
        return new Box2(corner, corner + size);
    }

    private TileLayoutObstacleKind? GetObstacle(Entity<MapGridComponent> grid, Vector2i index, TileLayoutCell cell)
    {
        if (IsBlocked(grid, index, cell) && (cell.Tile == null || !HasOnlyTerrain(grid, index)))
            return TileLayoutObstacleKind.Structure;

        if (!IsSolid(cell))
            return null;

        _bodies.Clear();
        _lookup.GetLocalEntitiesIntersecting(
            grid.Owner,
            index,
            _bodies,
            flags: LookupFlags.Uncontained,
            gridComp: grid.Comp);

        TileLayoutObstacleKind? obstacle = null;
        foreach (var uid in _bodies)
        {
            var xform = Transform(uid);
            if (xform.Anchored || _map.LocalToTile(grid.Owner, grid.Comp, xform.Coordinates) != index)
                continue;

            if (_mobQuery.HasComp(uid))
                return TileLayoutObstacleKind.Mob;

            if (_fixturesQuery.TryComp(uid, out var fixtures) && BlocksMobs(fixtures))
                obstacle = TileLayoutObstacleKind.Structure;
        }

        return obstacle;
    }

    private bool HasOnlyTerrain(Entity<MapGridComponent> grid, Vector2i index)
    {
        if (!_biomeQuery.TryComp(grid, out var biome))
            return false;

        foreach (var uid in _map.GetAnchoredEntities(grid, index))
        {
            if (IsObstacle(uid) && !_biome.IsBiomeEntity((grid.Owner, biome, grid.Comp), index, uid))
                return false;
        }

        return true;
    }

    private bool IsSolid(TileLayoutCell cell)
    {
        foreach (var entity in cell.Entities)
        {
            if (ProtoMan.Index(entity).TryComp<FixturesComponent>(out var fixtures, Factory) && BlocksMobs(fixtures))
                return true;
        }

        return false;
    }

    private static bool BlocksMobs(FixturesComponent fixtures)
    {
        foreach (var fixture in fixtures.Fixtures.Values)
        {
            if (fixture.Hard && (fixture.CollisionLayer & (int) CollisionGroup.MobMask) != 0)
                return true;
        }

        return false;
    }
}

/// <summary>
/// Что не даёт поставить постройку.
/// </summary>
/// <param name="Kind">Вид помехи.</param>
/// <param name="Tile">Тайл, на котором она стоит. Для чужой сетки - центр постройки.</param>
public readonly record struct TileLayoutObstacle(TileLayoutObstacleKind Kind, Vector2i Tile);

public enum TileLayoutObstacleKind : byte
{
    /// <summary>
    /// Площадку накрывает другая сетка.
    /// </summary>
    Grid,

    /// <summary>
    /// На клетке стоит что-то непроходимое, или под ней нет земли.
    /// </summary>
    Structure,

    /// <summary>
    /// Там, где встанет стена или мебель, кто-то есть.
    /// </summary>
    Mob,
}
