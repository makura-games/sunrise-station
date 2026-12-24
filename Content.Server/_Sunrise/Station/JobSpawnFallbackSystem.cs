using Content.Server._Sunrise.Shuttles.Systems;
using Content.Server._Sunrise.Spawners.PreferredSpawn;
using Content.Server.Shuttles.Systems;
using Content.Server.Spawners.Components;
using Content.Server.Spawners.EntitySystems;
using Content.Server.Station.Systems;
using Content.Shared.Roles;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Server._Sunrise.Station;

/// <summary>
/// Ставит роль без своей точки появления на точку похожей роли, пока <see cref="SpawnPointSystem"/>
/// не отправила её на первую попавшуюся.
/// </summary>
public sealed partial class JobSpawnFallbackSystem : EntitySystem
{
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private StationSpawningSystem _stationSpawning = default!;
    [Dependency] private StationSystem _station = default!;

    public override void Initialize()
    {
        base.Initialize();

        // Криокапсулы, особые точки и прибытие важнее запасной точки.
        SubscribeLocalEvent<PlayerSpawningEvent>(OnPlayerSpawning,
            before: [typeof(SpawnPointSystem)],
            after:
            [
                typeof(ContainerSpawnPointSystem),
                typeof(PreferredSpawnSystem),
                typeof(ArrivalsSystem),
                typeof(SunriseArrivalsSystem),
            ]);
    }

    private void OnPlayerSpawning(PlayerSpawningEvent args)
    {
        if (args.SpawnResult != null ||
            args.DesiredSpawnPointType == SpawnPointType.Observer ||
            args.Job is not { } job ||
            args.Station is not { } station ||
            !TryComp<JobSpawnFallbackComponent>(station, out var comp) ||
            !comp.Jobs.TryGetValue(job, out var fallbacks) ||
            !TryPickPoint(station, job, args.DesiredSpawnPointType, fallbacks, out var point))
        {
            return;
        }

        args.SpawnResult = _stationSpawning.SpawnPlayerMob(point, job, args.HumanoidCharacterProfile, station);
    }

    /// <summary>
    /// Выбирает точку самой подходящей роли. Если на станции есть точка, которая подходит и без замены,
    /// ничего не делает.
    /// </summary>
    private bool TryPickPoint(
        EntityUid station,
        ProtoId<JobPrototype> job,
        SpawnPointType desired,
        List<ProtoId<JobPrototype>> fallbacks,
        out EntityCoordinates point)
    {
        point = default;

        var best = fallbacks.Count;
        var candidates = new List<EntityCoordinates>();

        var points = EntityQueryEnumerator<SpawnPointComponent, TransformComponent>();
        while (points.MoveNext(out var uid, out var spawnPoint, out var xform))
        {
            if (_station.GetOwningStation(uid, xform) != station)
                continue;

            if (spawnPoint.SpawnType == SpawnPointType.LateJoin && desired != SpawnPointType.Job)
                return false;

            if (spawnPoint.SpawnType != SpawnPointType.Job)
                continue;

            if (spawnPoint.Job is not { } pointJob || pointJob == job)
                return false;

            var priority = fallbacks.IndexOf(pointJob);
            if (priority < 0 || priority > best)
                continue;

            if (priority < best)
            {
                best = priority;
                candidates.Clear();
            }

            candidates.Add(xform.Coordinates);
        }

        if (candidates.Count == 0)
            return false;

        point = _random.Pick(candidates);
        return true;
    }
}
