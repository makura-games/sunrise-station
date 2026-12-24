#nullable enable
using System.Collections.Generic;
using System.Numerics;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._Sunrise.Helpers;

/// <summary>
/// Общее для тестов под открытым небом: ровная земля, которая, как у планеты, сама является картой, и шаттл.
/// </summary>
public abstract class GroundFixture : GameTest
{
    private const int GroundRadius = 12;

    [SidedDependency(Side.Server)] private readonly SharedMapSystem _map = default!;
    [SidedDependency(Side.Server)] private readonly SharedTransformSystem _transform = default!;

    protected Entity<MapGridComponent> Ground { get; private set; }

    /// <summary>
    /// Сетка из одного тайла. Пока её не посадили методом <see cref="LandShuttle"/>, стоит далеко в стороне.
    /// </summary>
    protected Entity<MapGridComponent> Shuttle { get; private set; }

    public override PoolSettings PoolSettings => PsDisconnected;

    [SetUp]
    public async Task CreateGround()
    {
        var testMap = await Pair.CreateTestMap();
        await Server.WaitPost(() =>
        {
            Shuttle = testMap.Grid;
            LandShuttle(100, 100);

            var tiles = new List<(Vector2i GridIndices, Tile Tile)>();
            for (var x = -GroundRadius; x <= GroundRadius; x++)
            {
                for (var y = -GroundRadius; y <= GroundRadius; y++)
                {
                    tiles.Add((new Vector2i(x, y), testMap.Tile.Tile));
                }
            }

            Ground = (testMap.MapUid, SEntMan.EnsureComponent<MapGridComponent>(testMap.MapUid));
            _map.SetTiles(Ground, tiles);
        });
    }

    /// <summary>
    /// Середина тайла земли.
    /// </summary>
    protected EntityCoordinates At(int x, int y)
    {
        return _map.GridTileToLocal(Ground, Ground.Comp, new Vector2i(x, y));
    }

    /// <summary>
    /// Тайл земли, на котором или над которым находится сущность.
    /// </summary>
    protected Vector2i GetTile(EntityUid uid)
    {
        return _map.WorldToTile(Ground, Ground.Comp, _transform.GetWorldPosition(uid));
    }

    protected void MoveTo(EntityUid uid, int x, int y)
    {
        _transform.SetCoordinates(uid, At(x, y));
    }

    /// <summary>
    /// Ставит шаттл так, чтобы середина его тайла оказалась ровно над серединой тайла земли.
    /// </summary>
    protected void LandShuttle(int x, int y, Angle rotation = default)
    {
        var middle = new Vector2(0.5f, 0.5f);
        _transform.SetLocalPositionRotation(Shuttle, new Vector2(x, y) + middle - rotation.RotateVec(middle), rotation);
    }
}
