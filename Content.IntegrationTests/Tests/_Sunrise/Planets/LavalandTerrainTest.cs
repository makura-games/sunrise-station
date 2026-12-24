#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server._Sunrise.Planets;
using Content.Server.Parallax;
using Content.Shared._Sunrise.Parallax.Biomes.Layers;
using Content.Shared.Parallax.Biomes.Layers;
using Robust.Shared.GameObjects;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._Sunrise.Planets;

/// <summary>
/// Проверяет ландшафт Лаваленда по самим слоям биома, без загрузки чанков.
/// </summary>
[TestFixture]
public sealed class LavalandTerrainTest : GameTest
{
    private const string Profile = "SunriseLavaland";
    private const string Rock = "SunriseLavalandRock";
    private const string Lava = "FloorLavaEntity";
    private const string SafeZone = "Safe";

    /// <summary>
    /// Прямоугольник размером с корпус станции.
    /// </summary>
    private static readonly Box2i Station = new(-80, -60, 80, 60);

    /// <summary>
    /// Сколько процентов породы в зоне должна составлять руда.
    /// </summary>
    private static readonly Dictionary<string, float> OreShares = new()
    {
        ["Near"] = 4f,
        ["Middle"] = 6f,
        ["Deep"] = 8f,
    };

    // Типизированная пустота выбирает перегрузку, которая не смотрит на реальные тайлы.
    private static readonly Entity<MapGridComponent>? NoGrid = null;

    [SidedDependency(Side.Server)] private readonly BiomeSystem _biome = default!;

    [TestCase(1)]
    [TestCase(2)]
    [TestCase(3)]
    [RunOnSide(Side.Server)]
    [Description("Rock and lava cover about half of the land, the rest can be walked, and distant rock is richer.")]
    public void LandIsPassableAndRich(int seed)
    {
        var profile = SProtoMan.Index<PlanetProfilePrototype>(Profile);
        var zones = new BiomeZoneLayer
        {
            Bounds = Station,
            Zones = profile.Zones,
            Noise = profile.ZoneNoise,
            Distortion = profile.ZoneDistortion,
        };

        var layers = new List<IBiomeLayer> { zones };
        var area = Station.Enlarged((int) profile.Range);
        var entities = new string?[area.Width, area.Height];

        Parallel.For(0, area.Width, x =>
        {
            for (var y = 0; y < area.Height; y++)
            {
                entities[x, y] = GetEntity(layers, area.BottomLeft + new Vector2i(x, y), seed);
            }
        });

        var entitiesByZone = new Dictionary<string, List<string?>>();
        var open = new HashSet<Vector2i>();

        for (var x = 0; x < area.Width; x++)
        {
            for (var y = 0; y < area.Height; y++)
            {
                var tile = area.BottomLeft + new Vector2i(x, y);
                var distance = BiomeZoneLayer.GetDistance(Station, tile + Vector2Helpers.Half);

                if (distance <= 0f || distance > profile.Range)
                    continue;

                entitiesByZone.GetOrNew(_biome.GetZone(zones, tile, seed)!.ID).Add(entities[x, y]);

                if (entities[x, y] == null)
                    open.Add(tile);
            }
        }

        var openCount = open.Count;
        var reachable = RemoveReachable(open, Station.BottomLeft - Vector2i.One);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(entitiesByZone[SafeZone], Is.All.Null, "Nothing must stand next to the station.");
            Assert.That(100f * reachable / openCount, Is.GreaterThanOrEqualTo(85f), "Too much land is cut off.");

            foreach (var (zone, oreShare) in OreShares)
            {
                var blocked = entitiesByZone[zone].Where(entity => entity != null).ToList();
                var rock = blocked.Where(entity => entity != Lava).ToList();
                var ore = rock.Count(entity => entity != Rock);

                Assert.That(
                    100f * blocked.Count / entitiesByZone[zone].Count,
                    Is.InRange(45f, 65f),
                    $"Cover of {zone}.");
                Assert.That(100f * ore / rock.Count, Is.EqualTo(oreShare).Within(1.5f), $"Ore share of {zone}.");
            }
        }
    }

    private string? GetEntity(List<IBiomeLayer> layers, Vector2i tile, int seed)
    {
        // Земля обязана быть везде: без неё чтение Value уронит тест.
        _biome.TryGetTile(tile, layers, seed, NoGrid, out var ground);
        _biome.TryGetEntity(tile, layers, ground!.Value, seed, NoGrid, out var entity);
        return entity;
    }

    /// <summary>
    /// Убирает из набора всё, куда можно дойти от начального тайла, и возвращает число убранных тайлов.
    /// </summary>
    private static int RemoveReachable(HashSet<Vector2i> open, Vector2i start)
    {
        var count = 0;
        var queue = new Queue<Vector2i>();
        queue.Enqueue(start);

        while (queue.TryDequeue(out var tile))
        {
            if (!open.Remove(tile))
                continue;

            count++;
            queue.Enqueue(tile + Vector2i.Up);
            queue.Enqueue(tile + Vector2i.Down);
            queue.Enqueue(tile + Vector2i.Left);
            queue.Enqueue(tile + Vector2i.Right);
        }

        return count;
    }
}
