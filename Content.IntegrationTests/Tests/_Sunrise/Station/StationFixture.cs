#nullable enable
using System.Collections.Generic;
using System.Numerics;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server.Station.Systems;
using Content.Shared.Station;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._Sunrise.Station;

/// <summary>
/// Общее для тестов станций и планет: корпуса из голой обшивки и станции на них.
/// Методы вызываются в потоке сервера, а всё созданное ими удаляется после теста.
/// </summary>
public abstract class StationFixture : GameTest
{
    [SidedDependency(Side.Server)] private readonly ITileDefinitionManager _tileDefs = default!;
    [SidedDependency(Side.Server)] private readonly SharedMapSystem _map = default!;
    [SidedDependency(Side.Server)] private readonly SharedTransformSystem _transform = default!;
    [SidedDependency(Side.Server)] private readonly StationSystem _station = default!;

    private readonly List<EntityUid> _created = new();

    public override PoolSettings PoolSettings => PsDisconnected;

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

    /// <summary>
    /// Карта, которая ещё не инициализирована и стоит на паузе: в таком виде она ждёт начала раунда.
    /// </summary>
    protected MapId CreateLobbyMap()
    {
        return CreateMap(runMapInit: false);
    }

    /// <summary>
    /// Квадратный корпус на своей карте.
    /// </summary>
    protected Entity<MapGridComponent> CreateHull(bool inLobby = false)
    {
        return CreateHull(CreateMap(!inLobby), Vector2.Zero);
    }

    /// <summary>
    /// Квадратный корпус, у которого начало координат в левом нижнем углу.
    /// </summary>
    protected Entity<MapGridComponent> CreateHull(MapId mapId, Vector2 position, Angle rotation = default, int size = 5)
    {
        var plating = new Tile(_tileDefs["Plating"].TileId);
        var tiles = new List<(Vector2i GridIndices, Tile Tile)>();
        for (var x = 0; x < size; x++)
        {
            for (var y = 0; y < size; y++)
            {
                tiles.Add((new Vector2i(x, y), plating));
            }
        }

        var hull = _map.CreateGridEntity(mapId);
        _map.SetTiles(hull, tiles);
        _transform.SetLocalPositionRotation(hull, position, rotation);
        return hull;
    }

    /// <summary>
    /// Ставит сущность в середину клетки корпуса.
    /// </summary>
    protected EntityUid Place(Entity<MapGridComponent> hull, string prototype, Vector2i tile, Angle rotation = default)
    {
        return SEntMan.SpawnAttachedTo(prototype, _map.GridTileToLocal(hull, hull.Comp, tile), rotation: rotation);
    }

    protected EntityUid CreateStation(string prototype, params EntityUid[] hulls)
    {
        var station = _station.InitializeNewStation(new StationConfig { StationPrototype = prototype }, hulls);
        _created.Add(station);
        return station;
    }

    protected Vector2i TileOf(EntityUid uid)
    {
        return _transform.GetGridOrMapTilePosition(uid);
    }

    private MapId CreateMap(bool runMapInit)
    {
        _created.Add(_map.CreateMap(out var mapId, runMapInit));
        return mapId;
    }
}
