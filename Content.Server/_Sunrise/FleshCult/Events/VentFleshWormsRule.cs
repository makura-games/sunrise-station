using System.Linq;
using Content.Server.Station.Components;
using Content.Server.StationEvents.Components;
using Content.Server.StationEvents.Events;
using Content.Shared.GameTicking.Components;
using Content.Shared.Station.Components;

namespace Content.Server._Sunrise.FleshCult.Events;

public sealed partial class VentFleshWormsRule : StationEventSystem<VentFleshWormsRuleComponent>
{
    protected override void Started(EntityUid uid, VentFleshWormsRuleComponent component, GameRuleComponent gameRule, GameRuleStartedEvent args)
    {
        base.Started(uid, component, gameRule, args);

        if (!TryGetRandomStation(out var targetStation))
            return;

        if (!TryComp(targetStation, out StationDataComponent? data))
        {
            Logger.Info("TargetStation not have StationDataComponent");
            return;
        }

        var spawnLocations = EntityQuery<VentCritterSpawnLocationComponent, TransformComponent>().ToList();

        var grids = data.Grids.ToHashSet();
        spawnLocations.RemoveAll(
            backupSpawnLoc =>
                IsProtectedFromStationEvents(backupSpawnLoc.Item1.Owner) ||
                backupSpawnLoc.Item2.GridUid is not { } grid || !grids.Contains(grid));

        RobustRandom.Shuffle(spawnLocations);

        var spawnAmount = RobustRandom.Next(10, 20);
        Sawmill.Info($"Spawning {spawnAmount} of {component.SpawnedPrototypeWorm}");
        foreach (var location in spawnLocations)
        {
            if (spawnAmount-- == 0)
                break;

            var coords = Transform(location.Item1.Owner);
            Spawn(component.SpawnedPrototypeWorm, coords.Coordinates);
        }
    }
}
