using Content.Shared.Mobs.Systems;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._Sunrise.TileAttacks;

/// <summary>
/// Ведёт преследователей, которые оставляют за собой атаки по тайлам.
/// </summary>
public sealed partial class TileAttackChaserSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private TileAttackSystem _tileAttack = default!;

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<TileAttackChaserComponent>();
        while (query.MoveNext(out var uid, out var comp))
        {
            if (now < comp.NextStep)
                continue;

            if (now >= comp.EndTime || !TryStep(comp))
            {
                QueueDel(uid);
                continue;
            }

            comp.NextStep += comp.StepDelay + comp.StepDelayPerRage * comp.Rage;
        }
    }

    /// <summary>
    /// Выпускает преследователя.
    /// </summary>
    /// <param name="caster">От чьего имени он бьёт. Вместе с ним исчезнет и преследователь.</param>
    /// <param name="origin">Откуда он пойдёт.</param>
    /// <param name="target">За кем он пойдёт.</param>
    /// <param name="chaser">Прототип преследователя.</param>
    /// <param name="rage">Ярость выпустившего от 0 до 1.</param>
    /// <param name="quarterTurns">
    /// На сколько четвертей оборота первый отрезок отвёрнут от цели: так несколько преследователей расходятся.
    /// </param>
    public bool TryStart(
        EntityUid caster,
        EntityCoordinates origin,
        EntityUid target,
        EntProtoId<TileAttackChaserComponent> chaser,
        float rage = 0f,
        int quarterTurns = 0)
    {
        if (TerminatingOrDeleted(caster) || TerminatingOrDeleted(target) || !_transform.IsValid(origin))
            return false;

        var position = _transform.ToMapCoordinates(origin);
        var targetPosition = _transform.GetMapCoordinates(target);
        if (position.MapId != targetPosition.MapId || !_map.TryFindGridAt(position, out var gridUid, out var gridComp))
            return false;

        var grid = new Entity<MapGridComponent>(gridUid, gridComp);
        var tile = _map.TileIndicesFor(grid, position);
        var comp = Comp<TileAttackChaserComponent>(SpawnAttachedTo(chaser, _map.GridTileToLocal(grid, gridComp, tile)));

        var direction = GetDirection(_map.TileIndicesFor(grid, targetPosition) - tile, Vector2i.Zero);
        for (var i = 0; i < quarterTurns; i++)
        {
            direction = TurnLeft(direction);
        }

        comp.Caster = caster;
        comp.Target = target;
        comp.Rage = rage;
        comp.Grid = grid;
        comp.Tile = tile;
        comp.Direction = direction;
        comp.StepsLeft = comp.StepsPerTurn;
        comp.NextStep = _timing.CurTime;
        comp.EndTime = _timing.CurTime + comp.Lifetime;
        return true;
    }

    /// <returns>Есть ли ещё смысл в преследовании.</returns>
    private bool TryStep(TileAttackChaserComponent comp)
    {
        // У гнезда или турели нет состояния моба, для них достаточно существовать.
        if (TerminatingOrDeleted(comp.Caster) || _mobState.IsDead(comp.Caster) || !_mobState.IsAlive(comp.Target))
            return false;

        if (TerminatingOrDeleted(comp.Grid) || !TryComp<MapGridComponent>(comp.Grid, out var gridComp))
            return false;

        var grid = new Entity<MapGridComponent>(comp.Grid, gridComp);
        var target = _transform.GetMapCoordinates(comp.Target);
        if (target.MapId != Transform(grid).MapID)
            return false;

        Move(comp, _map.TileIndicesFor(grid, target));

        var origin = _map.GridTileToLocal(grid, gridComp, comp.Tile);
        _tileAttack.TryStart(comp.Caster, origin, comp.Target, comp.Attack, comp.Rage);
        return true;
    }

    private void Move(TileAttackChaserComponent comp, Vector2i target)
    {
        if (comp.TargetSpread is { } spread)
        {
            comp.Tile = target + new Vector2i(_random.Next(-spread, spread + 1), _random.Next(-spread, spread + 1));
            return;
        }

        if (comp.StepsLeft <= 0)
        {
            comp.Direction = GetDirection(target - comp.Tile, comp.Direction);
            comp.StepsLeft = comp.StepsPerTurn;
        }

        comp.StepsLeft--;
        comp.Tile += comp.Direction;
    }

    /// <summary>
    /// Направление к цели, сначала по той оси, где до неё дальше. Назад преследователь не поворачивает,
    /// иначе шаг в сторону от него не спасал бы.
    /// </summary>
    private Vector2i GetDirection(Vector2i delta, Vector2i previous)
    {
        var horizontal = new Vector2i(Math.Sign(delta.X), 0);
        var vertical = new Vector2i(0, Math.Sign(delta.Y));
        var (first, second) = Math.Abs(delta.X) >= Math.Abs(delta.Y) ? (horizontal, vertical) : (vertical, horizontal);

        if (first != Vector2i.Zero && first != -previous)
            return first;

        if (second != Vector2i.Zero && second != -previous)
            return second;

        var side = previous == Vector2i.Zero ? Vector2i.Right : TurnLeft(previous);
        return _random.Prob(0.5f) ? side : -side;
    }

    private static Vector2i TurnLeft(Vector2i direction)
    {
        return new Vector2i(-direction.Y, direction.X);
    }
}
