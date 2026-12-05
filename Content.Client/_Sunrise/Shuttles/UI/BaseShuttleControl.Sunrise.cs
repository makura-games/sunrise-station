#pragma warning disable IDE0130 // Пространство имён vanilla-контрола сохраняется для partial-расширения.
using System.Numerics;
using Content.Shared.Maps;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;

namespace Content.Client.Shuttles.UI;

public partial class BaseShuttleControl
{
    // Sunrise added start - описания тайлов и кэш геометрии для отрисовки по точкам
    [Dependency] private ITileDefinitionManager _tileDef = default!;

    private readonly List<(Vector2i Pos, ContentTileDefinition Def)> _gridTileList = new();
    private readonly Dictionary<Vector2i, List<TileEdge>> _gridTileEdges = new();
    private readonly List<(Vector2 Start, Vector2 End)> _edges = new();
    // Sunrise added end

    /// <summary>
    ///     Строит треугольники и границы сетки из многоугольников тайлов.
    /// </summary>
    private void BuildSunriseTileGeometry(Entity<MapGridComponent> grid, GridDrawData gridData)
    {
        var tileSize = grid.Comp.TileSize;
        var rator = Maps.GetAllTiles(grid.Owner, grid.Comp);

        _gridTileList.Clear();
        _gridTileEdges.Clear();
        _edges.Clear();

        // Первый проход: треугольники многоугольников и интервалы сторон для поиска соседей.
        while (rator.MoveNext(out var tileRef))
        {
            var index = tileRef.Value.GridIndices;
            var def = (ContentTileDefinition) _tileDef[tileRef.Value.Tile.TypeId];
            _gridTileList.Add((index, def));

            // Форма выпуклая, поэтому веером от первой вершины получаем весь многоугольник.
            var bl = Maps.TileToVector(grid, index);
            var origin = bl + def.Vertices[0] * tileSize;
            var prevVert = bl + def.Vertices[1] * tileSize;
            for (var i = 2; i < def.Vertices.Count; i++)
            {
                var vert = bl + def.Vertices[i] * tileSize;
                gridData.Vertices.Add(origin);
                gridData.Vertices.Add(prevVert);
                gridData.Vertices.Add(vert);
                prevVert = vert;
            }

            var sides = new List<TileEdge>();
            prevVert = def.Vertices[^1];
            foreach (var vert in def.Vertices)
            {
                var side = GetSide(prevVert, vert, out var min, out var max);
                if (side != TileSide.None)
                    sides.Add(new TileEdge(side, min, max));

                prevVert = vert;
            }

            _gridTileEdges[index] = sides;
        }

        // Второй проход: из каждой стороны вычитаем участки, закрытые соседом.
        foreach (var (index, def) in _gridTileList)
        {
            var bl = Maps.TileToVector(grid, index);
            var prevVert = def.Vertices[^1];

            foreach (var vert in def.Vertices)
            {
                var side = GetSide(prevVert, vert, out var min, out var max);

                if (side == TileSide.None)
                {
                    // Диагональное ребро не может быть перекрыто соседом по кардинальной стороне.
                    _edges.Add((bl + prevVert * tileSize, bl + vert * tileSize));
                    prevVert = vert;
                    continue;
                }

                var covered = new List<TileEdge>();
                if (_gridTileEdges.TryGetValue(index + SideOffset(side), out var neighborSides))
                {
                    var opposite = OppositeSide(side);
                    foreach (var neighborSide in neighborSides)
                    {
                        if (neighborSide.Side == opposite)
                            covered.Add(neighborSide);
                    }
                }

                foreach (var (start, end) in SubtractInterval(min, max, covered))
                {
                    Vector2 from;
                    Vector2 to;

                    if (side is TileSide.West or TileSide.East)
                    {
                        var x = side == TileSide.West ? 0f : 1f;
                        from = bl + new Vector2(x, start) * tileSize;
                        to = bl + new Vector2(x, end) * tileSize;
                    }
                    else
                    {
                        var y = side == TileSide.South ? 0f : 1f;
                        from = bl + new Vector2(start, y) * tileSize;
                        to = bl + new Vector2(end, y) * tileSize;
                    }

                    _edges.Add((from, to));
                }

                prevVert = vert;
            }
        }
    }

    /// <summary>
    ///     Возвращает кардинальную сторону отрезка и интервал вдоль неё.
    ///     Для западной/восточной стороны интервал задаётся координатой Y, для южной/северной — X.
    /// </summary>
    private static TileSide GetSide(Vector2 from, Vector2 to, out float min, out float max)
    {
        min = 0f;
        max = 0f;

        if (from.X == 0f && to.X == 0f)
        {
            min = MathF.Min(from.Y, to.Y);
            max = MathF.Max(from.Y, to.Y);
            return TileSide.West;
        }

        if (from.X == 1f && to.X == 1f)
        {
            min = MathF.Min(from.Y, to.Y);
            max = MathF.Max(from.Y, to.Y);
            return TileSide.East;
        }

        if (from.Y == 0f && to.Y == 0f)
        {
            min = MathF.Min(from.X, to.X);
            max = MathF.Max(from.X, to.X);
            return TileSide.South;
        }

        if (from.Y == 1f && to.Y == 1f)
        {
            min = MathF.Min(from.X, to.X);
            max = MathF.Max(from.X, to.X);
            return TileSide.North;
        }

        return TileSide.None;
    }

    private static Vector2i SideOffset(TileSide side) => side switch
    {
        TileSide.West => new Vector2i(-1, 0),
        TileSide.East => new Vector2i(1, 0),
        TileSide.South => new Vector2i(0, -1),
        TileSide.North => new Vector2i(0, 1),
        _ => Vector2i.Zero,
    };

    private static TileSide OppositeSide(TileSide side) => side switch
    {
        TileSide.West => TileSide.East,
        TileSide.East => TileSide.West,
        TileSide.South => TileSide.North,
        TileSide.North => TileSide.South,
        _ => TileSide.None,
    };

    /// <summary>
    ///     Вычитает из отрезка интервалы, покрытые соседом.
    /// </summary>
    private static List<(float Min, float Max)> SubtractInterval(float min, float max, List<TileEdge> covered)
    {
        var result = new List<(float Min, float Max)> { (min, max) };

        foreach (var cover in covered)
        {
            for (var i = result.Count - 1; i >= 0; i--)
            {
                var (start, end) = result[i];
                if (cover.Max <= start || cover.Min >= end)
                    continue;

                result.RemoveAt(i);
                if (cover.Min > start)
                    result.Add((start, cover.Min));
                if (cover.Max < end)
                    result.Add((cover.Max, end));
            }
        }

        return result;
    }

    private enum TileSide : byte
    {
        None,
        West,
        East,
        South,
        North,
    }

    private readonly record struct TileEdge(TileSide Side, float Min, float Max);
}
