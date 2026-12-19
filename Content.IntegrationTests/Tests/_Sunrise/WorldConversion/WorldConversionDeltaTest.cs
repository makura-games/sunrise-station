using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Server._Sunrise.WorldConversion;
using Content.Shared._Sunrise.WorldConversion;
using Content.Shared.Maps;
using Robust.Shared.EntitySerialization;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._Sunrise.WorldConversion;

[TestFixture]
public sealed class WorldConversionDeltaTest
{
    [TestPrototypes]
    private const string Prototypes = """
        - type: worldConversionMap
          id: SunriseTestDeltaNeutralWorldConversion
          defaultFloorTile: FloorWood
        """;

    /// <summary>Конвертирует настоящую станцию Delta целиком либо в заданном радиусе и сверяет исходные тайлы и структуры.</summary>
    [TestCase(null, "ClockworkWorldConversion")]
    [TestCase(24f, "SunriseTestDeltaNeutralWorldConversion")]
    public async Task SunriseDeltaConversionWave(float? radius, string conversionMap)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var em = server.EntMan;
        var maps = server.System<SharedMapSystem>();
        var transform = server.System<SharedTransformSystem>();
        var conversion = server.System<WorldConversionSystem>();
        var tiles = server.ResolveDependency<ITileDefinitionManager>();

        // Загружаем карту без инициализации, чтобы изолировать конверсию от атмосферы и раундовых спавнеров.
        var map = new TestMapData();
        var loaded = false;
        await server.WaitPost(() =>
        {
            var loader = server.System<MapLoaderSystem>();
            loaded = loader.TryLoadMap(new ResPath("/Maps/_Sunrise/Station/delta.yml"),
                out var loadedMap, out var grids,
                DeserializationOptions.Default with { InitializeMaps = false });
            if (!loaded)
                return;

            map.MapUid = loadedMap!.Value.Owner;
            map.MapId = loadedMap.Value.Comp.MapId;
            map.Grid = grids!.Single();
        });

        await server.WaitAssertion(() => Assert.That(loaded, Is.True));

        var before = new Dictionary<Vector2i, Tile>();
        var structures = new List<(EntityUid Uid, string Prototype, bool Reached)>();
        var expectedPrototypes = new Dictionary<string, string>
        {
            ["WallSolid"] = "WallClock",
            ["WallReinforced"] = "WallClockReinforced",
            ["Airlock"] = "PinionAirlock",
            ["AirlockGlass"] = "PinionAirlockGlass",
            ["Table"] = "TableBrass",
            ["Chair"] = "ChairBrass",
        };
        var target = tiles[conversionMap == "ClockworkWorldConversion" ? "FloorBrass" : "FloorWood"].TileId;
        var epicenter = Vector2.Zero;
        var expectedChanges = 0;
        var expectedOutside = 0;
        var started = false;

        await server.WaitPost(() =>
        {
            foreach (var tile in maps.GetAllTiles(map.Grid, map.Grid.Comp))
                before.Add(tile.GridIndices, tile.Tile);
            if (before.Count == 0)
                return;

            var centerTile = before.Keys.MinBy(index => ((Vector2) index - map.Grid.Comp.LocalAABB.Center).LengthSquared());
            epicenter = transform.ToMapCoordinates(maps.GridTileToLocal(map.Grid, map.Grid.Comp, centerTile)).Position;
            var query = em.AllEntityQueryEnumerator<MetaDataComponent, TransformComponent>();
            while (query.MoveNext(out var uid, out var meta, out var xform))
            {
                if (xform.MapID != map.MapId || meta.EntityPrototype is not { } prototype ||
                    !expectedPrototypes.ContainsKey(prototype.ID))
                    continue;
                var reached = radius == null ||
                    Vector2.DistanceSquared(transform.GetWorldPosition(xform), epicenter) <= radius.Value * radius.Value;
                structures.Add((uid, prototype.ID, reached));
            }
            foreach (var (indices, tile) in before)
            {
                var position = transform.ToMapCoordinates(maps.GridTileToLocal(map.Grid, map.Grid.Comp, indices)).Position;
                if (radius is { } limit && Vector2.DistanceSquared(position, epicenter) > limit * limit)
                    expectedOutside++;
                else if (tile.TypeId != target)
                    expectedChanges++;
            }
            var center = new MapCoordinates(epicenter, map.MapId);
            started = conversionMap == "ClockworkWorldConversion"
                ? conversion.TryStartWaveFromPrototype(center, "SunriseRatvarWave", duration: 19, radius: radius)
                : conversion.TryStartWave(center, conversionMap,
                    new WorldConversionWaveSettings { Radius = radius, Duration = 1 });
        });

        await server.WaitAssertion(() =>
        {
            Assert.That(before.Count, Is.GreaterThan(10000), "Загружена неполная Delta.");
            Assert.That(started, Is.True);
        });

        await WorldConversionWaveTest.RunWaveToCompletion(pair, conversion);

        await server.WaitAssertion(() =>
        {
            foreach (var (indices, oldTile) in before)
            {
                var position = transform.ToMapCoordinates(maps.GridTileToLocal(map.Grid, map.Grid.Comp, indices)).Position;
                var reached = radius == null || Vector2.DistanceSquared(position, epicenter) <= radius.Value * radius.Value;
                var actual = maps.GetTileRef(map.Grid, indices).Tile;
                if (reached)
                    Assert.That(actual.TypeId, Is.EqualTo(target), $"Тайл {indices} не обращён.");
                else
                    Assert.That(actual, Is.EqualTo(oldTile), $"Тайл {indices} изменён за пределами радиуса.");
            }
            Assert.That(conversion.WaveConvertedTiles, Is.EqualTo(expectedChanges));
            if (radius == null)
            {
                Assert.That(structures.Count, Is.GreaterThan(100));
                foreach (var (uid, _, _) in structures)
                    Assert.That(em.Deleted(uid) || em.IsQueuedForDeletion(uid), Is.True);
                var actualCounts = expectedPrototypes.Values.Distinct().ToDictionary(id => id, _ => 0);
                var query = em.AllEntityQueryEnumerator<MetaDataComponent, TransformComponent>();
                while (query.MoveNext(out _, out var meta, out var xform))
                {
                    if (xform.MapID == map.MapId && meta.EntityPrototype is { } prototype &&
                        actualCounts.ContainsKey(prototype.ID))
                        actualCounts[prototype.ID]++;
                }
                foreach (var group in structures.GroupBy(source => expectedPrototypes[source.Prototype]))
                    Assert.That(actualCounts[group.Key], Is.GreaterThanOrEqualTo(group.Count()));
            }
            else
            {
                Assert.That(expectedChanges, Is.GreaterThan(100));
                Assert.That(expectedOutside, Is.GreaterThan(10000));
                foreach (var (uid, prototype, reached) in structures)
                {
                    if (!reached)
                    {
                        Assert.That(em.Deleted(uid), Is.False);
                        Assert.That(em.GetComponent<MetaDataComponent>(uid).EntityPrototype!.ID, Is.EqualTo(prototype));
                    }
                }
            }
        });

        await server.WaitPost(() => maps.DeleteMap(map.MapId));
        await pair.CleanReturnAsync();
    }
}
