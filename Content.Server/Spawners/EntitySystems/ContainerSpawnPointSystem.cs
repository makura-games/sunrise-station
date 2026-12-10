using Content.Server.GameTicking;
using Content.Server.Spawners.Components;
using Content.Server.Station.Systems;
using Content.Shared.Preferences;
using Robust.Server.Containers;
using Robust.Shared.Containers;
using Robust.Shared.Random;

namespace Content.Server.Spawners.EntitySystems;

public sealed partial class ContainerSpawnPointSystem : EntitySystem
{
    [Dependency] private ContainerSystem _container = default!;
    [Dependency] private GameTicker _gameTicker = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private StationSystem _station = default!;
    [Dependency] private StationSpawningSystem _stationSpawning = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<PlayerSpawningEvent>(HandlePlayerSpawning, before: new []{ typeof(SpawnPointSystem) });
        InitializeSunrise(); // Sunrise added - подписка на CVar игнорирования приоритета спавна
    }

    public void HandlePlayerSpawning(PlayerSpawningEvent args)
    {
        if (args.SpawnResult != null)
            return;

        if (args.DesiredSpawnPointType == SpawnPointType.Observer)
            return;

        // If it's just a spawn pref check if it's for cryo (silly).
        // Sunrise edit start - опциональное игнорирование выбранного игроком приоритета спавна
        var isCryoPreferred = !_ignoreSpawnPriority
            && args.HumanoidCharacterProfile?.SpawnPriority == SpawnPriorityPreference.Cryosleep;
        if (!isCryoPreferred &&
            (!ProtoMan.Resolve(args.Job, out var jobProto) || jobProto.JobEntity == null))
        {
            return;
        }
        // Sunrise edit end

        var query = EntityQueryEnumerator<ContainerSpawnPointComponent, ContainerManagerComponent, TransformComponent>();
        var cryoContainers = new List<Entity<ContainerSpawnPointComponent, ContainerManagerComponent, TransformComponent>>();

        while (query.MoveNext(out var uid, out var spawnPoint, out var container, out var xform))
        {
            if (args.Station != null && _station.GetOwningStation(uid, xform) != args.Station)
                continue;

            // If it's unset, then we allow it to be used for both roundstart and midround joins
            if (spawnPoint.SpawnType == SpawnPointType.Unset)
            {
                // make sure we also check the job here for various reasons.
                if (spawnPoint.Job == null || spawnPoint.Job == args.Job)
                    cryoContainers.Add((uid, spawnPoint, container, xform));
                continue;
            }

            if (_gameTicker.RunLevel == GameRunLevel.InRound &&
                spawnPoint.SpawnType == SpawnPointType.LateJoin &&
                args.DesiredSpawnPointType != SpawnPointType.Job)
            {
                cryoContainers.Add((uid, spawnPoint, container, xform));
            }

            if ((_gameTicker.RunLevel != GameRunLevel.InRound || args.DesiredSpawnPointType == SpawnPointType.Job) &&
                spawnPoint.SpawnType == SpawnPointType.Job &&
                (args.Job == null || spawnPoint.Job == args.Job))
            {
                cryoContainers.Add((uid, spawnPoint, container, xform));
            }
        }

        if (cryoContainers.Count == 0)
            return;

        _random.Shuffle(cryoContainers);
        var spawnCoords = cryoContainers[0].Comp3.Coordinates;

        args.SpawnResult = _stationSpawning.SpawnPlayerMob(
            spawnCoords,
            args.Job,
            args.HumanoidCharacterProfile,
            args.Station);

        foreach (var (uid, spawnPoint, manager, xform) in cryoContainers)
        {
            if (!_container.TryGetContainer(uid, spawnPoint.ContainerId, out var container, manager))
                continue;

            if (!_container.Insert(args.SpawnResult.Value, container, containerXform: xform))
                continue;

            var ev = new ContainerSpawnEvent(args.SpawnResult.Value);
            RaiseLocalEvent(uid, ref ev);

            return;
        }

        // Даже если не удалось поместить в контейнер - моб уже заспавнен на координатах криокапсулы
    }
}

/// <summary>
/// Raised on a container when a player is spawned into it.
/// </summary>
[ByRefEvent]
public record struct ContainerSpawnEvent(EntityUid Player);
