using System.Numerics;
using Content.Shared._Sunrise.TileAttacks;
using Content.Shared.Physics;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Random;

namespace Content.Server._Sunrise.TileAttacks;

public sealed partial class TileAttackSystem
{
    // Стены и окна непроходимы, а закрытые двери узнаются только по запрету на взаимодействие сквозь них.
    private const int WallLayers = (int) (CollisionGroup.Impassable | CollisionGroup.InteractImpassable);

    /// <summary>
    /// Рамка квадрата с таким радиусом: 0 — один центральный тайл, 1 — восемь тайлов вокруг него.
    /// </summary>
    public static IEnumerable<Vector2i> GetRing(Vector2i centre, int radius)
    {
        for (var y = -radius; y <= radius; y++)
        {
            // Верхняя и нижняя строки сплошные, от остальных в рамку входят только края.
            var stride = Math.Abs(y) == radius ? 1 : radius * 2;
            for (var x = -radius; x <= radius; x += stride)
            {
                yield return centre + new Vector2i(x, y);
            }
        }
    }

    /// <summary>
    /// Раскладывает форму по шагам. Пустые шаги остаются на месте: они тоже занимают время.
    /// </summary>
    private List<List<Vector2i>> GetSteps(
        Entity<MapGridComponent> grid,
        Vector2i centre,
        Vector2 direction,
        TileAttackShape shape,
        float rage,
        int extraTargets)
    {
        return shape switch
        {
            TileAttackSquare square => GetSquareSteps(grid, centre, square, rage),
            TileAttackLines lines => GetLineSteps(grid, centre, direction, lines, rage),
            TileAttackScatter scatter => GetScatterSteps(grid, centre, scatter, extraTargets),
            _ => throw new NotImplementedException($"Unknown tile attack shape {shape.GetType()}"),
        };
    }

    private List<List<Vector2i>> GetSquareSteps(
        Entity<MapGridComponent> grid,
        Vector2i centre,
        TileAttackSquare shape,
        float rage)
    {
        var radius = shape.Radius + (int) (shape.RadiusPerRage * rage);
        var steps = new List<List<Vector2i>>();

        for (var ring = Math.Max(shape.InnerRadius + 1, 0); ring <= radius; ring++)
        {
            if (shape.Expand || steps.Count == 0)
                steps.Add(new List<Vector2i>());

            AddRing(grid, centre, ring, steps[^1]);
        }

        return steps;
    }

    private List<List<Vector2i>> GetLineSteps(
        Entity<MapGridComponent> grid,
        Vector2i centre,
        Vector2 direction,
        TileAttackLines shape,
        float rage)
    {
        var length = shape.Length + (int) (shape.LengthPerRage * rage);
        var steps = new List<List<Vector2i>>();
        for (var i = 0; i <= (shape.Stepped ? length : 0); i++)
        {
            steps.Add(new List<Vector2i>());
        }

        AddTile(grid, centre, steps[0]);

        var start = shape.RelativeToTarget ? Snap(direction.ToAngle(), shape.SnapAngle) : Angle.Zero;
        var visited = new HashSet<Vector2i> { centre };

        foreach (var angle in shape.Angles)
        {
            // Делим на большую ось: каждый шаг сдвигает линию ровно на один тайл и не оставляет дыр.
            var offset = (start + angle).ToVec();
            offset /= Math.Max(Math.Abs(offset.X), Math.Abs(offset.Y));

            for (var i = 1; i <= length; i++)
            {
                var tile = centre + Round(offset * i);
                if (shape.StopAtWalls && IsWall(grid, tile))
                    break;

                if (visited.Add(tile))
                    AddTile(grid, tile, steps[shape.Stepped ? i : 0]);
            }
        }

        return steps;
    }

    private List<List<Vector2i>> GetScatterSteps(
        Entity<MapGridComponent> grid,
        Vector2i centre,
        TileAttackScatter shape,
        int extraTargets)
    {
        var candidates = new List<Vector2i>();
        for (var ring = 0; ring <= shape.Radius; ring++)
        {
            AddRing(grid, centre, ring, candidates);
        }

        var wanted = (int) MathF.Round(candidates.Count * shape.Chance + shape.TilesPerExtraTarget * extraTargets);
        var count = Math.Min(Math.Min(wanted, shape.MaxTiles), candidates.Count);

        var tiles = new List<Vector2i>();
        for (var i = 0; i < count; i++)
        {
            tiles.Add(_random.PickAndTake(candidates));
        }

        return new List<List<Vector2i>> { tiles };
    }

    private void AddRing(Entity<MapGridComponent> grid, Vector2i centre, int radius, List<Vector2i> tiles)
    {
        foreach (var tile in GetRing(centre, radius))
        {
            AddTile(grid, tile, tiles);
        }
    }

    private void AddTile(Entity<MapGridComponent> grid, Vector2i tile, List<Vector2i> tiles)
    {
        if (_map.TryGetTile(grid.Comp, tile, out var data) && !data.IsEmpty)
            tiles.Add(tile);
    }

    private bool IsWall(Entity<MapGridComponent> grid, Vector2i tile)
    {
        foreach (var uid in _map.GetAnchoredEntities(grid, tile))
        {
            if (_physicsQuery.TryComp(uid, out var body) &&
                body.CanCollide &&
                body.Hard &&
                (body.CollisionLayer & WallLayers) != 0)
                return true;
        }

        return false;
    }

    /// <summary>
    /// Записывает непустые шаги в компонент и считает, когда какой начинается.
    /// </summary>
    private static void AddSteps(
        ActiveTileAttackComponent comp,
        TileAttackPrototype attack,
        List<List<Vector2i>> steps,
        ushort tileSize)
    {
        var offset = attack.Delay;
        for (var i = 0; i < steps.Count; i++)
        {
            if (i > 0)
                offset += attack.StepDelay + attack.StepDelayRemaining * (steps.Count - 1 - i);

            var tiles = steps[i];
            if (tiles.Count == 0)
                continue;

            var bounds = GetTileBounds(tiles[0], tileSize);
            foreach (var tile in tiles)
            {
                bounds = bounds.Union(GetTileBounds(tile, tileSize));
                comp.TileSteps.Add(tile, comp.Steps.Count);
            }

            comp.Steps.Add(new TileAttackStep(offset, tiles, bounds));
        }
    }

    /// <summary>
    /// Направление на точку в осях сетки. Если её нет или она на центральном тайле, бить туда, куда смотрит атакующий.
    /// </summary>
    private Vector2 GetDirection(
        EntityUid caster,
        Entity<MapGridComponent> grid,
        Vector2i centre,
        EntityCoordinates? aim)
    {
        if (aim is { } coordinates && _transform.IsValid(coordinates))
        {
            var target = _transform.ToMapCoordinates(coordinates);
            if (target.MapId == Transform(grid).MapID && _map.TileIndicesFor(grid, target) != centre)
            {
                var local = Vector2.Transform(target.Position, _transform.GetInvWorldMatrix(grid));
                return local - _map.TileCenterToVector(grid, centre);
            }
        }

        return (_transform.GetWorldRotation(caster) - _transform.GetWorldRotation(grid)).ToWorldVec();
    }

    private static Angle Snap(Angle angle, Angle step)
    {
        return step.Theta > 0 ? new Angle(Math.Round(angle.Theta / step.Theta) * step.Theta) : angle;
    }

    private static Vector2i Round(Vector2 vector)
    {
        return new Vector2i(
            (int) MathF.Round(vector.X, MidpointRounding.AwayFromZero),
            (int) MathF.Round(vector.Y, MidpointRounding.AwayFromZero));
    }

    private static Box2 GetTileBounds(Vector2i tile, ushort tileSize)
    {
        return Box2.FromDimensions(tile * tileSize, new Vector2(tileSize, tileSize));
    }
}
