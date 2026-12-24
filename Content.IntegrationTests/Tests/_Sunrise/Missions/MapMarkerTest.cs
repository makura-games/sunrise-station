#nullable enable
using System.Collections.Generic;
using System.Numerics;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server._Sunrise.MapMarkers;
using Content.Server.Station.Systems;
using Content.Shared.Pinpointer;
using Content.Shared.Station;
using Content.Shared.Station.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._Sunrise.Missions;

/// <summary>
/// Метки на картах станции: где они стоят, кто их видит и что бывает, когда карта корпуса собирается заново.
/// </summary>
[TestOf(typeof(MapMarkerSystem))]
public sealed class MapMarkerTest : GameTest
{
    private const string Station = "SunriseMapMarkerTestStation";
    private const string Text = "Storm sensor";

    /// <summary>
    /// За это время система точно обновит метки хотя бы раз.
    /// </summary>
    private const float RefreshSeconds = 3f;

    private static readonly Color MarkerColor = Color.Orange;

    [TestPrototypes]
    private const string Prototypes = $@"
- type: entity
  id: {Station}
  parent: BaseStation
";

    [SidedDependency(Side.Server)] private readonly ITileDefinitionManager _tileDefs = default!;
    [SidedDependency(Side.Server)] private readonly MapMarkerSystem _markers = default!;
    [SidedDependency(Side.Server)] private readonly SharedMapSystem _map = default!;
    [SidedDependency(Side.Server)] private readonly SharedTransformSystem _transform = default!;
    [SidedDependency(Side.Server)] private readonly StationSystem _station = default!;

    private readonly List<EntityUid> _created = new();

    [TearDown]
    public async Task DeleteCreated()
    {
        await Server.WaitPost(() =>
        {
            foreach (var uid in _created)
            {
                if (!SEntMan.Deleted(uid))
                    SEntMan.DeleteEntity(uid);
            }
        });
    }

    [Test]
    [PairConfig(nameof(PsDisconnected))]
    [RunOnSide(Side.Server)]
    public void MarkerStandsInTheAxesOfEveryHull()
    {
        var mapId = CreateMap();
        var hull = CreateHull(mapId, new Vector2(10, 0), Angle.FromDegrees(90));
        var shuttle = CreateHull(mapId, new Vector2(-30, 5));
        CreateStation(hull, shuttle);
        var target = CreateTarget(mapId, new Vector2(10, 20));

        _markers.SetMarker(target, "Unknown signal", Color.Red);
        _markers.SetMarker(target, Text, MarkerColor);

        using (Assert.EnterMultipleScope())
        {
            AssertBeacon(hull, target, new Vector2(20, 0));
            AssertBeacon(shuttle, target, new Vector2(40, 15));
        }
    }

    [Test]
    [PairConfig(nameof(PsDisconnected))]
    [RunOnSide(Side.Server)]
    public void RebuiltMapKeepsTheMarker()
    {
        var mapId = CreateMap();
        var hull = CreateHull(mapId, Vector2.Zero);
        var station = CreateStation(hull);
        var target = CreateTarget(mapId, new Vector2(0, 20));
        _markers.SetMarker(target, Text, MarkerColor);

        _station.RemoveGridFromStation(station, hull);
        _station.AddGridToStation(station, hull);
        AssertBeacon(hull, target, new Vector2(0, 20));

        // Без средней клетки корпус распадается на две части, и карты обеих собираются с нуля.
        _map.SetTile(hull, new Vector2i(1, 0), Tile.Empty);
        var parts = SComp<StationDataComponent>(station).Grids;
        Assert.That(parts, Has.Count.EqualTo(2), "The hull did not split");

        using (Assert.EnterMultipleScope())
        {
            foreach (var part in parts)
            {
                AssertBeacon(part, target, Vector2.Transform(new Vector2(0, 20), _transform.GetInvWorldMatrix(part)));
            }
        }
    }

    [Test]
    [PairConfig(nameof(PsDisconnected))]
    public async Task MarkerFollowsTheTargetAndTheStation()
    {
        Entity<MapGridComponent> hull = default;
        EntityUid target = default;

        await Server.WaitPost(() =>
        {
            var mapId = CreateMap();
            hull = CreateHull(mapId, Vector2.Zero);
            CreateStation(hull);
            target = CreateTarget(mapId, new Vector2(0, 20));
            _markers.SetMarker(target, Text, MarkerColor);

            _transform.SetWorldPosition(target, new Vector2(30, 20));
            _transform.SetWorldPosition(hull, new Vector2(0, -10));
        });

        await RunSeconds(RefreshSeconds);

        await Server.WaitAssertion(() => AssertBeacon(hull, target, new Vector2(30, 30)));
    }

    [TestCase(false, Description = "Метку сняли")]
    [TestCase(true, Description = "Отмеченная сущность исчезла")]
    [PairConfig(nameof(PsDisconnected))]
    [RunOnSide(Side.Server)]
    public void RemovedMarkerDisappearsAtOnce(bool deleteTarget)
    {
        var mapId = CreateMap();
        var hull = CreateHull(mapId, Vector2.Zero);
        CreateStation(hull);
        var target = CreateTarget(mapId, new Vector2(0, 20));
        _markers.SetMarker(target, Text, MarkerColor);
        Assert.That(SComp<NavMapComponent>(hull).Beacons, Has.Count.EqualTo(1));

        if (deleteTarget)
            SDeleteNow(target);
        else
            _markers.RemoveMarker(target);

        Assert.That(SComp<NavMapComponent>(hull).Beacons, Is.Empty);
    }

    [Test]
    [PairConfig(nameof(PsDisconnected))]
    public async Task OnlyStationsOnTheSameMapShowTheMarker()
    {
        EntityUid hull = default;
        EntityUid ruin = default;
        EntityUid target = default;

        await Server.WaitAssertion(() =>
        {
            var mapId = CreateMap();
            hull = CreateHull(mapId, Vector2.Zero);
            ruin = CreateHull(mapId, new Vector2(50, 0));
            SEntMan.AddComponent<NavMapComponent>(ruin);
            CreateStation(hull);
            target = CreateTarget(mapId, new Vector2(0, 20));
            _markers.SetMarker(target, Text, MarkerColor);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(HasBeacon(hull, target), Is.True);
                Assert.That(HasBeacon(ruin, target), Is.False, "A grid without a station shows the marker");
            }

            _transform.SetMapCoordinates(target, new MapCoordinates(0, 20, CreateMap()));
        });

        await RunSeconds(RefreshSeconds);

        await Server.WaitAssertion(() =>
            Assert.That(HasBeacon(hull, target), Is.False, "The station still shows a target that left its map"));
    }

    [Test]
    public async Task ClientsReceiveTheMarker()
    {
        EntityUid hull = default;
        EntityUid target = default;

        await Server.WaitPost(() =>
        {
            var mapId = CreateMap();
            hull = CreateHull(mapId, Vector2.Zero);
            CreateStation(hull);
            target = CreateTarget(mapId, new Vector2(0, 20));
        });
        await RunUntilSynced();

        var netTarget = SEntMan.GetNetEntity(target);
        var clientMap = CComp<NavMapComponent>(ToClientUid(hull));

        await Server.WaitPost(() => _markers.SetMarker(target, Text, MarkerColor));
        await RunUntilSynced();
        await Client.WaitAssertion(() => Assert.That(clientMap.Beacons.ContainsKey(netTarget), Is.True));

        await Server.WaitPost(() => _markers.RemoveMarker(target));
        await RunUntilSynced();
        await Client.WaitAssertion(() => Assert.That(clientMap.Beacons.ContainsKey(netTarget), Is.False));
    }

    private MapId CreateMap()
    {
        _created.Add(_map.CreateMap(out var mapId));
        return mapId;
    }

    /// <summary>
    /// Корпус из трёх клеток в ряд, начало координат в крайней левой.
    /// </summary>
    private Entity<MapGridComponent> CreateHull(MapId mapId, Vector2 position, Angle rotation = default)
    {
        var plating = new Tile(_tileDefs["Plating"].TileId);
        var grid = _map.CreateGridEntity(mapId);
        _map.SetTiles(grid,
            new List<(Vector2i GridIndices, Tile Tile)>
            {
                (new Vector2i(0, 0), plating),
                (new Vector2i(1, 0), plating),
                (new Vector2i(2, 0), plating),
            });
        _transform.SetLocalPositionRotation(grid, position, rotation);
        return grid;
    }

    private EntityUid CreateStation(params EntityUid[] grids)
    {
        var station = _station.InitializeNewStation(new StationConfig { StationPrototype = Station }, grids);
        _created.Add(station);
        return station;
    }

    private EntityUid CreateTarget(MapId mapId, Vector2 position)
    {
        return SEntMan.SpawnEntity(null, new MapCoordinates(position, mapId));
    }

    private bool HasBeacon(EntityUid grid, EntityUid target)
    {
        return SComp<NavMapComponent>(grid).Beacons.ContainsKey(SEntMan.GetNetEntity(target));
    }

    private void AssertBeacon(EntityUid grid, EntityUid target, Vector2 position)
    {
        var beacons = SComp<NavMapComponent>(grid).Beacons;
        var name = SToPrettyString(grid);

        Assert.That(beacons, Has.Count.EqualTo(1), $"Wrong number of beacons on {name}");
        Assert.That(beacons.TryGetValue(SEntMan.GetNetEntity(target), out var beacon), Is.True, $"No marker on {name}");
        Assert.That(beacon.Text, Is.EqualTo(Text));
        Assert.That(beacon.Color, Is.EqualTo(MarkerColor));
        Assert.That((beacon.Position - position).Length(),
            Is.LessThan(0.01f),
            $"The marker on {name} is at {beacon.Position}, not at {position}");
    }
}
