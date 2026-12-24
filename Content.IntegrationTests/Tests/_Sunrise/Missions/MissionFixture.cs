#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.IntegrationTests.Tests._Sunrise.Planets;
using Content.IntegrationTests.Tests.Helpers;
using Content.Server._Sunrise.Missions;
using Content.Server._Sunrise.Missions.Components;
using Content.Server._Sunrise.Planets.Components;
using Content.Server.Station.Systems;
using Content.Shared.Mind;
using Content.Shared.Pinpointer;
using Content.Shared.Stacks;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Sunrise.Missions;

/// <summary>
/// Общее для тестов миссий: ровная планета со станцией, простые цели и экипаж.
/// Методы, которые возвращают не <see cref="Task"/>, вызываются в потоке сервера.
/// </summary>
public abstract class MissionFixture : PlanetFixture
{
    private sealed class FinishedListenerSystem : TestListenerSystem<StationMissionFinishedEvent>;

    /// <summary>
    /// Станция на планете, но без доски миссий.
    /// </summary>
    protected const string PlainStation = "SunriseMissionTestPlainStation";

    /// <summary>
    /// Консоль с доской миссий, которая работает и без питания.
    /// </summary>
    protected const string Board = "SunriseMissionTestBoard";

    protected const string Mob = "SunriseMissionTestMob";

    /// <summary>
    /// Площадка с сущностью <see cref="Target"/>.
    /// </summary>
    protected const string Poi = "SunriseMissionTestPoi";

    /// <summary>
    /// Цель, которую нужно уничтожить.
    /// </summary>
    protected const string Target = "SunriseMissionTestTarget";

    protected const string Text = "sunrise-missions-ui-title";

    /// <summary>
    /// Обязательные тексты миссии, сами по себе тестам не важные.
    /// </summary>
    protected const string Texts = $@"name: {Text}
  description: {Text}
  crew: {Text}
  rewardDescription: {Text}";

    protected const float PoiMinDistance = 20f;
    protected const float PoiMaxDistance = 60f;

    private static readonly ProtoId<StackPrototype> Ticket = "SalvageTicket";

    [TestPrototypes]
    private static readonly string SharedPrototypes = $@"
- type: biomeTemplate
  id: SunriseMissionTestPlain
  layers:
  - !type:BiomeTileLayer
    threshold: -1
    tile: FloorBasalt

- type: planetProfile
  id: SunriseMissionTestPlanet
  name: sunrise-planets-lavaland-name
  range: 200
  preloadRange: 8
  zones:
  - id: Plain
    biome: SunriseMissionTestPlain
  atmosphere:
    volume: 2500
    temperature: 293.15
    moles:
      Oxygen: 21.82
      Nitrogen: 82.1

- type: entity
  id: {PlainStation}
  parent: BaseStation
  components:
  - type: StationPlanet
    profile: SunriseMissionTestPlanet
  - type: TestListener

- type: entity
  id: {Board}
  parent: SunriseComputerStationMissions
  components:
  - type: ApcPowerReceiver
    needsPower: false

- type: planetPoi
  id: {Poi}
  source: !type:EntityPoiSource
    prototype: {Target}
  radius: 1
  spacing: 10
  minDistance: {PoiMinDistance}
  maxDistance: {PoiMaxDistance}

- type: entity
  id: {Target}
  components:
  - type: MissionTargetDestroyed

- type: entity
  id: {Mob}
  parent: [ BaseMob, MobDamageable ]
  components:
  - type: StandingState
  - type: Crawler
  - type: ComplexInteraction
";

    [SidedDependency(Side.Server)] private readonly FinishedListenerSystem _finished = default!;
    [SidedDependency(Side.Server)] private readonly SharedMapSystem _map = default!;
    [SidedDependency(Side.Server)] private readonly SharedMindSystem _mind = default!;
    [SidedDependency(Side.Server)] private readonly SharedTransformSystem _transform = default!;
    [SidedDependency(Side.Server)] private readonly StationMissionSystem _missions = default!;
    [SidedDependency(Side.Server)] private readonly StationSystem _station = default!;

    /// <summary>
    /// Станция на планете, где уже идёт время.
    /// </summary>
    protected EntityUid CreateStation(string prototype, out Entity<PlanetComponent> planet)
    {
        planet = CreatePlanet(prototype);
        _map.InitializeMap(planet.Owner);
        return planet.Comp.Station!.Value;
    }

    /// <summary>
    /// Создаёт станцию, дожидается миссии на её доске и берёт эту миссию.
    /// </summary>
    protected async Task<StartedMission> StartMission(string stationPrototype, string mission)
    {
        Entity<PlanetComponent> planet = default;
        Entity<StationMissionsComponent> station = default;
        await Server.WaitAssertion(() =>
            station = SEntity<StationMissionsComponent>(CreateStation(stationPrototype, out planet)));

        await WaitForOffer(station, mission);

        List<EntityUid> targets = new();
        await Server.WaitAssertion(() => targets = Accept(station, mission));
        return new StartedMission(station, planet, targets);
    }

    /// <summary>
    /// Ждёт, пока доска не предложит миссию.
    /// </summary>
    protected async Task WaitForOffer(Entity<StationMissionsComponent> station, string mission)
    {
        await PoolManager.WaitUntil(Server, () => IsOffered(station, mission));
    }

    protected static bool IsOffered(StationMissionsComponent missions, string mission)
    {
        foreach (var offer in missions.Offers)
        {
            if (offer.Mission.Id == mission)
                return true;
        }

        return false;
    }

    /// <summary>
    /// Берёт миссию, которая висит на доске, и возвращает её цели в том порядке, в каком они записаны в прототипе.
    /// </summary>
    protected List<EntityUid> Accept(Entity<StationMissionsComponent> station, string mission)
    {
        Assert.That(_missions.TryAccept(station, mission, null), Is.True, $"Could not accept {mission}");
        return new List<EntityUid>(SComp<ActiveStationMissionComponent>(station).Targets);
    }

    /// <summary>
    /// Ждёт конца миссии и проверяет её итог.
    /// </summary>
    protected async Task WaitForEnd(EntityUid station, bool success)
    {
        await PoolManager.WaitUntil(Server, () => !SEntMan.HasComponent<ActiveStationMissionComponent>(station));

        await Server.WaitAssertion(() =>
        {
            var results = _finished.GetEvents(station).Select(ev => ev.Success).ToArray();
            Assert.That(results, Is.EqualTo(new[] { success }));
        });
    }

    protected EntityUid GetHull(EntityUid station)
    {
        return _station.GetLargestGrid(station)!.Value;
    }

    /// <summary>
    /// Место на корпусе станции. Корпус квадратный, пять на пять клеток.
    /// </summary>
    protected EntityCoordinates OnHull(EntityUid station, int x, int y)
    {
        return new EntityCoordinates(GetHull(station), x + 0.5f, y + 0.5f);
    }

    protected Vector2i GetTile(EntityUid uid)
    {
        return _transform.GetWorldPosition(uid).Floored();
    }

    /// <summary>
    /// Видна ли сущность на карте станции.
    /// </summary>
    protected bool IsMarked(EntityUid station, EntityUid uid)
    {
        return SComp<NavMapComponent>(GetHull(station)).Beacons.ContainsKey(SEntMan.GetNetEntity(uid));
    }

    /// <summary>
    /// Моб с разумом: участниками миссии считаются разумы, а не тела.
    /// </summary>
    protected EntityUid SpawnCrew(EntityCoordinates coordinates, string prototype = Mob)
    {
        var mob = SSpawnAtPosition(prototype, coordinates);
        _mind.TransferTo(_mind.CreateMind(null), mob);
        return mob;
    }

    /// <summary>
    /// Сколько тикетов у моба в руках и под ногами.
    /// </summary>
    protected int CountTickets(EntityUid mob)
    {
        var position = _transform.GetMapCoordinates(mob);
        var count = 0;

        var stacks = SEntMan.EntityQueryEnumerator<StackComponent, TransformComponent>();
        while (stacks.MoveNext(out _, out var stack, out var xform))
        {
            if (stack.StackTypeId == Ticket && _transform.GetMapCoordinates(xform).InRange(position, 1f))
                count += stack.Count;
        }

        return count;
    }

    /// <param name="Station">Станция, которая взяла миссию.</param>
    /// <param name="Planet">Планета под этой станцией.</param>
    /// <param name="Targets">Цели в том порядке, в каком они записаны в прототипе.</param>
    protected readonly record struct StartedMission(
        Entity<StationMissionsComponent> Station,
        Entity<PlanetComponent> Planet,
        List<EntityUid> Targets);
}
