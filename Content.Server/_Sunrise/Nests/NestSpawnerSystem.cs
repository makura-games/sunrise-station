using Content.Server._Sunrise.Helpers;
using Content.Shared.Destructible;
using Content.Shared.EntityTable;
using Content.Shared.Mobs.Systems;
using Robust.Shared.Map;
using Robust.Shared.Timing;

namespace Content.Server._Sunrise.Nests;

/// <summary>
/// Населяет округу гнёзд мобами, пока рядом есть живые игроки.
/// </summary>
public sealed partial class NestSpawnerSystem : EntitySystem
{
    [Dependency] private EntityTableSystem _entityTable = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SurroundingsSystem _surroundings = default!;

    /// <summary>
    /// Как часто спящее гнездо проверяет, не подошёл ли кто-нибудь.
    /// </summary>
    private static readonly TimeSpan SleepInterval = TimeSpan.FromSeconds(1);

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<NestSpawnerComponent, DestructionEventArgs>(OnDestroyed);
    }

    private void OnDestroyed(Entity<NestSpawnerComponent> ent, ref DestructionEventArgs args)
    {
        if (ent.Comp.Remains is { } remains)
            Spawn(remains, Transform(ent).Coordinates);

        // Сама сущность удалится только в конце тика и могла бы успеть породить ещё одного моба.
        RemComp(ent, ent.Comp);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var query = EntityQueryEnumerator<NestSpawnerComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var nest, out var xform))
        {
            if (_timing.CurTime < nest.NextSpawn)
                continue;

            if (_surroundings.CountPlayers(xform.Coordinates, nest.ActivationRange) == 0)
            {
                nest.NextSpawn = _timing.CurTime + SleepInterval;
                continue;
            }

            nest.NextSpawn = _timing.CurTime + nest.Interval;
            RemoveDeadChildren(nest);
            if (nest.Children.Count < nest.MaxAlive)
                SpawnChild((uid, nest), xform.Coordinates);
        }
    }

    private void RemoveDeadChildren(NestSpawnerComponent nest)
    {
        for (var i = nest.Children.Count - 1; i >= 0; i--)
        {
            var child = nest.Children[i];
            if (TerminatingOrDeleted(child) || _mobState.IsDead(child))
                nest.Children.RemoveAt(i);
        }
    }

    private void SpawnChild(Entity<NestSpawnerComponent> ent, EntityCoordinates coordinates)
    {
        // В тесноте моб вылезает прямо из гнезда.
        _surroundings.TryFindFreeSpot(coordinates, ent.Comp.MinSpawnRange, ent.Comp.MaxSpawnRange, out var spot);

        foreach (var child in _entityTable.GetSpawns(ent.Comp.Table))
        {
            ent.Comp.Children.Add(Spawn(child, spot));
        }
    }
}
