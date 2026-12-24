using Content.Shared.Maps;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Physics;
using Robust.Shared.Map;
using Robust.Shared.Player;
using Robust.Shared.Random;

namespace Content.Server._Sunrise.Helpers;

/// <summary>
/// Отвечает, что творится вокруг точки: сколько рядом живых игроков и где есть свободное место.
/// </summary>
public sealed partial class SurroundingsSystem : EntitySystem
{
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private TurfSystem _turf = default!;

    private const int SpotAttempts = 20;

    /// <summary>
    /// Считает живых игроков в радиусе. Призраки не в счёт, у них нет <see cref="MobStateComponent"/>.
    /// </summary>
    public int CountPlayers(EntityCoordinates center, float range)
    {
        var position = _transform.ToMapCoordinates(center);
        var count = 0;

        // Перебор самих игроков дешевле поиска по карте, к тому же поиск не видит тех, кто сидит в мехе.
        var query = EntityQueryEnumerator<ActorComponent, MobStateComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out _, out var mobState, out var xform))
        {
            if (xform.MapID == position.MapId
                && _mobState.IsAlive(uid, mobState)
                && position.InRange(_transform.GetMapCoordinates(uid, xform), range))
            {
                count++;
            }
        }

        return count;
    }

    /// <summary>
    /// Ищет в кольце вокруг точки случайный тайл той же сетки, на котором может стоять моб.
    /// </summary>
    /// <param name="spot">Середина найденного тайла. Если ничего не нашлось, сама исходная точка.</param>
    /// <param name="playerDistance">Ближе этого расстояния к живым игрокам места не подходят.</param>
    public bool TryFindFreeSpot(
        EntityCoordinates center,
        float minRange,
        float maxRange,
        out EntityCoordinates spot,
        float playerDistance = 0f)
    {
        var grid = _transform.GetGrid(center);

        for (var i = 0; i < SpotAttempts; i++)
        {
            if (!_turf.TryGetTileRef(center.Offset(_random.NextVector2(minRange, maxRange)), out var tile)
                || tile.Value.GridUid != grid
                || _turf.IsSpace(tile.Value)
                || _turf.IsTileBlocked(tile.Value, CollisionGroup.MobMask))
            {
                continue;
            }

            spot = _turf.GetTileCenter(tile.Value);
            if (playerDistance <= 0f || CountPlayers(spot, playerDistance) == 0)
                return true;
        }

        spot = center;
        return false;
    }
}
