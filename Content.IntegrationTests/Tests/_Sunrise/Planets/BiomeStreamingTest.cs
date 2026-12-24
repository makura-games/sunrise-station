#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server._Sunrise.Parallax;
using Content.Server.Decals;
using Content.Server.Parallax;
using Content.Shared._Sunrise.Parallax.Biomes.Layers;
using Content.Shared._Sunrise.SunriseCCVars;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Damage.Systems;
using Content.Shared.Parallax.Biomes;
using Content.Shared.Parallax.Biomes.Layers;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Noise;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Sunrise.Planets;

[TestFixture]
[TestOf(typeof(BiomeSystem))]
public sealed class BiomeStreamingTest : GameTest
{
    private const int Seed = 1;
    private const int ChunkSize = 8;

    private const string Ground = "FloorBasalt";
    private const string Rock = "SunriseLavalandRock";
    private const string OreRock = "SunriseLavalandRockGold";
    private const string Lava = "FloorLavaEntity";

    private const string MixedTemplate = "SunriseTestBiomeMixed";
    private const string RockTemplate = "SunriseTestBiomeRock";
    private const string VeinTemplate = "SunriseTestBiomeVein";
    private const string ClearedTemplate = "SunriseTestBiomeCleared";
    private const string SteelTemplate = "SunriseTestBiomeSteel";
    private const string OreMarkers = "SunriseTestBiomeOre";
    private const string WallFixture = "SunriseTestBiomeWallFixture";

    [TestPrototypes]
    private const string Prototypes = $@"
- type: biomeTemplate
  id: {MixedTemplate}
  layers:
  - !type:BiomeTileLayer
    threshold: -1
    tile: {Ground}
  - !type:BiomeDecalLayer
    allowedTiles: [ {Ground} ]
    threshold: 0.5
    noise: {{ seed: 3, frequency: 1 }}
    decals: [ Basalt1 ]
  - !type:BiomeVeinLayer
    allowedTiles: [ {Ground} ]
    threshold: 0.5
    noise: {{ seed: 1, frequency: 1 }}
    entity: {Rock}
    veins:
    - entity: {Lava}
      threshold: 0.5
      noise: {{ seed: 2, frequency: 1 }}

- type: biomeTemplate
  id: {RockTemplate}
  layers:
  - !type:BiomeTileLayer
    threshold: -1
    tile: {Ground}
  - !type:BiomeVeinLayer
    allowedTiles: [ {Ground} ]
    threshold: 0.5
    noise: {{ seed: 1, frequency: 1 }}
    entity: {Rock}

- type: biomeTemplate
  id: {VeinTemplate}
  layers:
  - !type:BiomeTileLayer
    threshold: -1
    tile: {Ground}
  - !type:BiomeVeinLayer
    allowedTiles: [ {Ground} ]
    threshold: 0.5
    noise: {{ seed: 1, frequency: 1 }}
    entity: {Rock}
    veins:
    - entity: {Lava}
      threshold: -1

- type: biomeTemplate
  id: {ClearedTemplate}
  layers:
  - !type:BiomeTileLayer
    threshold: -1
    tile: {Ground}
  - !type:BiomeDecalLayer
    allowedTiles: [ {Ground} ]
    threshold: -1
    decals: [ Basalt1 ]
  - !type:BiomeVeinLayer
    allowedTiles: [ {Ground} ]
    threshold: 0.5
    noise: {{ seed: 1, frequency: 1 }}
    entity: {Rock}
  - !type:BiomeClearingLayer
    allowedTiles: [ {Ground} ]
    threshold: -1

- type: biomeTemplate
  id: {SteelTemplate}
  layers:
  - !type:BiomeTileLayer
    threshold: -1
    tile: FloorSteel

- type: biomeMarkerLayer
  id: {OreMarkers}
  entityMask:
    {Rock}: {OreRock}
  size: 64
  radius: 4
  maxCount: 100
  minGroupSize: 3
  maxGroupSize: 3

- type: entity
  id: {WallFixture}
  components:
  - type: Transform
    anchored: true
";

    private static readonly ProtoId<DamageTypePrototype> Structural = "Structural";

    /// <summary>
    /// Область вокруг наблюдателя, в которой тесты ищут скалы и лаву.
    /// </summary>
    private static readonly Box2i Home = new(-12, -12, 12, 12);

    /// <summary>
    /// Все чанки, которые наблюдатель запрашивает при обычной дальности загрузки.
    /// </summary>
    private static readonly Box2i LoadRange = new(-32, -32, 40, 40);

    // Типизированная пустота выбирает перегрузку, которая не смотрит на реальные тайлы.
    private static readonly Entity<MapGridComponent>? NoGrid = null;

    [SidedDependency(Side.Server)] private readonly BiomeSystem _biome = default!;
    [SidedDependency(Side.Server)] private readonly DamageableSystem _damageable = default!;
    [SidedDependency(Side.Server)] private readonly DecalSystem _decals = default!;
    [SidedDependency(Side.Server)] private readonly SharedMapSystem _map = default!;

    private EntityUid _mapUid;
    private EntityUid _viewer;

    public override PoolSettings PoolSettings => new() { Connected = true, Dirty = true };

    private Entity<BiomeComponent, MapGridComponent> Planet =>
        new(_mapUid, SComp<BiomeComponent>(_mapUid), SComp<MapGridComponent>(_mapUid));

    [Test]
    [Description("A chunk unloads untouched rock and lava and brings them back, but keeps everything players changed.")]
    public async Task ReloadedChunkKeepsChanges()
    {
        await CreateMap(true);
        await Enter();

        var rocks = new List<Vector2i>();
        var lavaTile = Vector2i.Zero;
        var untouched = EntityUid.Invalid;
        var damaged = EntityUid.Invalid;
        var supporting = EntityUid.Invalid;
        var lava = EntityUid.Invalid;

        await Server.WaitAssertion(() =>
        {
            rocks = FindTiles(Rock);
            Assert.That(rocks, Has.Count.GreaterThanOrEqualTo(4));

            lavaTile = FindTiles(Lava).First();
            lava = GetAnchored(lavaTile)!.Value;
            untouched = GetAnchored(rocks[0])!.Value;
            damaged = GetAnchored(rocks[1])!.Value;
            supporting = GetAnchored(rocks[2])!.Value;

            _damageable.ChangeDamage(damaged, new DamageSpecifier(SProtoMan.Index(Structural), 10));
            SEntMan.SpawnEntity(WallFixture, _map.GridTileToLocal(_mapUid, Planet.Comp2, rocks[2]));
            SEntMan.DeleteEntity(GetAnchored(rocks[3]));
        });

        await Leave();

        await Server.WaitAssertion(() =>
        {
            using (Assert.EnterMultipleScope())
            {
                Assert.That(IsLoaded(Home), Is.False);
                Assert.That(SEntMan.Deleted(untouched), Is.True, "Untouched rock must unload with its chunk.");
                Assert.That(SEntMan.Deleted(lava), Is.True, "Untouched lava must unload with its chunk.");
                Assert.That(SEntMan.Deleted(damaged), Is.False, "Damaged rock must not lose its damage.");
                Assert.That(
                    SEntMan.Deleted(supporting),
                    Is.False,
                    "Rock must stay under a thing anchored to its tile.");
            }
        });

        await Enter();

        await Server.WaitAssertion(() =>
        {
            using (Assert.EnterMultipleScope())
            {
                Assert.That(GetPrototype(rocks[0]), Is.EqualTo(Rock));
                Assert.That(GetPrototype(lavaTile), Is.EqualTo(Lava));
                Assert.That(GetAnchored(rocks[1]), Is.EqualTo((EntityUid?) damaged));
                Assert.That(GetAnchored(rocks[3]), Is.Null, "Mined rock must not grow back.");
            }
        });
    }

    [Test]
    [Description("Rock does not grow back on the place of mined ore that came from a marker layer.")]
    public async Task MinedMarkerOreStaysMined()
    {
        await CreateMap(false);
        await Server.WaitPost(() => _biome.AddMarkerLayer(_mapUid, Planet.Comp1, OreMarkers));
        await Enter();

        var ore = new List<Vector2i>();

        await Server.WaitAssertion(() =>
        {
            ore = FindTiles(OreRock);
            Assert.That(ore, Has.Count.GreaterThanOrEqualTo(2));
            SEntMan.DeleteEntity(GetAnchored(ore[0]));
        });

        await Leave();
        await Enter();

        await Server.WaitAssertion(() =>
        {
            using (Assert.EnterMultipleScope())
            {
                Assert.That(GetAnchored(ore[0]), Is.Null);
                Assert.That(GetPrototype(ore[1]), Is.EqualTo(OreRock), "Ore that nobody touched must stay.");
            }
        });
    }

    [Test]
    [Description("A map without the streaming component loads and unloads everything in one tick, as in vanilla.")]
    public async Task MapWithoutStreamingWorksAtOnce()
    {
        await CreateMap(false);

        await SetViewer(_viewer);
        await Server.WaitRunTicks(1);
        await Server.WaitAssertion(() => Assert.That(IsLoaded(LoadRange), Is.True));

        await SetViewer(null);
        await Server.WaitRunTicks(1);
        await Server.WaitAssertion(() => Assert.That(CountLoadedChunks(), Is.Zero));
    }

    [Test]
    [Description("Chunks near a viewer never wait, the others load within the budget.")]
    public async Task NearChunksIgnoreTheBudget()
    {
        const int budget = 4;
        await OverrideCVar(Side.Server, SunriseCCVars.BiomeStreamLoadChunks, budget);
        await CreateMap(true);

        await SetViewer(_viewer);
        await Server.WaitRunTicks(1);

        var near = 0;

        await Server.WaitAssertion(() =>
        {
            near = CountLoadedChunks();
            Assert.That(near, Is.GreaterThan(budget));
            // Квадрат, который клиент видит при обычном net.pvs_range.
            Assert.That(IsLoaded(new Box2i(-13, -13, 14, 14)), Is.True, "The player must not see unloaded ground.");
        });

        await Server.WaitRunTicks(1);
        await Server.WaitAssertion(() => Assert.That(CountLoadedChunks(), Is.EqualTo(near + budget)));

        await Server.WaitRunTicks(20);
        await Server.WaitAssertion(() => Assert.That(IsLoaded(LoadRange), Is.True));
    }

    [Test]
    [Description("A chunk stays loaded for a while after the last viewer has left.")]
    public async Task ChunkWaitsBeforeUnloading()
    {
        await CreateMap(true);
        await Server.WaitPost(() => SComp<BiomeStreamingComponent>(_mapUid).UnloadDelay = TimeSpan.FromSeconds(3));
        await Enter();

        await SetViewer(null);
        await RunSeconds(2);
        await Server.WaitAssertion(() => Assert.That(IsLoaded(LoadRange), Is.True));

        await RunSeconds(5);
        await Server.WaitAssertion(() => Assert.That(CountLoadedChunks(), Is.Zero));
    }

    [Test]
    [Description("A pinned area loads in the lobby without any viewers, under the budget, and never unloads.")]
    public async Task PinnedAreaStaysLoaded()
    {
        var area = new Box2i(0, 0, 40, 40);

        await CreateMap(true, initialized: false);
        await Server.WaitPost(() => _biome.PinArea(SEntity<BiomeStreamingComponent>(_mapUid), area));

        await Server.WaitRunTicks(1);
        await Server.WaitAssertion(() => Assert.That(IsLoaded(area), Is.False));

        await RunSeconds(4);
        await Server.WaitAssertion(() =>
        {
            using (Assert.EnterMultipleScope())
            {
                Assert.That(IsLoaded(area), Is.True);
                Assert.That(IsLoaded(new Box2i(40, 0, 48, 8)), Is.False, "Only the pinned area must load.");
            }
        });
    }

    [TestCase(false)]
    [TestCase(true)]
    [Description("A reserved area is bare ground, no matter whether its chunks were loaded before.")]
    public async Task ReservedAreaStaysBare(bool loadedBefore)
    {
        const int radius = 6;
        var centre = new Vector2i(3, -2);
        var circle = Tiles(new Box2i(centre - radius, centre + radius + 1))
            .Where(tile => (tile - centre).LengthSquared <= radius * radius)
            .ToList();

        await CreateMap(false);
        if (loadedBefore)
            await Enter();

        await Server.WaitAssertion(() =>
        {
            Assert.That(circle.Any(tile => !_biome.IsBiomeTileFree(Planet, tile)), Is.True);
            _biome.ReserveArea(Planet, centre, radius);
            AssertBare(circle);
        });

        await Leave();
        await Enter();

        await Server.WaitAssertion(() =>
        {
            AssertBare(circle);
            Assert.That(FindTiles(Rock), Is.Not.Empty, "Rocks outside of the circle must stay.");
        });
    }

    [TestCase(false)]
    [TestCase(true)]
    [Description("A reserved area loses rocks that outlived their chunk too, but keeps what players have anchored.")]
    public async Task ReservedAreaLosesForgottenRocks(bool loadedAgain)
    {
        await CreateMap(true);
        await Enter();

        var damagedTile = Vector2i.Zero;
        var fixtureTile = Vector2i.Zero;
        var damaged = EntityUid.Invalid;
        var supporting = EntityUid.Invalid;
        var fixture = EntityUid.Invalid;

        await Server.WaitAssertion(() =>
        {
            var rocks = FindTiles(Rock);
            Assert.That(rocks, Has.Count.GreaterThanOrEqualTo(2));
            (damagedTile, fixtureTile) = (rocks[0], rocks[1]);

            damaged = GetAnchored(damagedTile)!.Value;
            supporting = GetAnchored(fixtureTile)!.Value;
            _damageable.ChangeDamage(damaged, new DamageSpecifier(SProtoMan.Index(Structural), 10));
            fixture = SEntMan.SpawnEntity(WallFixture, _map.GridTileToLocal(_mapUid, Planet.Comp2, fixtureTile));
        });

        await Leave();
        if (loadedAgain)
            await Enter();

        await Server.WaitAssertion(() =>
        {
            Assert.That(
                SEntMan.Deleted(damaged) || SEntMan.Deleted(supporting),
                Is.False,
                "There is nothing to clear.");

            _biome.ReserveArea(Planet, damagedTile, 0);
            _biome.ReserveArea(Planet, fixtureTile, 0);

            using (Assert.EnterMultipleScope())
            {
                AssertBare([damagedTile]);
                Assert.That(SEntMan.Deleted(supporting), Is.True);
                Assert.That(
                    GetAnchored(fixtureTile),
                    Is.EqualTo((EntityUid?) fixture),
                    "The thing of the players must stay.");
            }
        });
    }

    [Test]
    [Description("Free tiles are known before the chunk is loaded.")]
    public async Task FreeTilesAreKnownInAdvance()
    {
        await CreateMap(false);

        var free = new HashSet<Vector2i>();

        await Server.WaitAssertion(() =>
        {
            free.UnionWith(Tiles(Home).Where(tile => _biome.IsBiomeTileFree(Planet, tile)));
            Assert.That(free, Has.Count.InRange(1, Home.Area - 1));
        });

        await Enter();

        await Server.WaitAssertion(() =>
        {
            foreach (var tile in Tiles(Home))
            {
                Assert.That(GetAnchored(tile) == null, Is.EqualTo(free.Contains(tile)), $"Wrong forecast for {tile}.");
                Assert.That(_biome.IsBiomeTileFree(Planet, tile), Is.EqualTo(free.Contains(tile)), $"{tile}");
            }
        });
    }

    [Test]
    [Description("A hole gets its ground back, but only in a loaded chunk.")]
    public async Task HoleIsRestoredInLoadedChunk()
    {
        await CreateMap(false);
        await Enter();

        await Server.WaitAssertion(() =>
        {
            var hole = Tiles(Home).First(tile => _biome.IsBiomeTileFree(Planet, tile));
            var ground = _map.GetTileRef(_mapUid, Planet.Comp2, hole).Tile;
            Assert.That(_biome.TryRestoreTile(Planet, hole), Is.False, "There is nothing to restore yet.");

            _map.SetTile(_mapUid, Planet.Comp2, hole, Tile.Empty);
            Assert.That(_biome.TryRestoreTile(Planet, hole), Is.True);
            Assert.That(_map.GetTileRef(_mapUid, Planet.Comp2, hole).Tile, Is.EqualTo(ground));
        });

        await Leave();
        await Server.WaitAssertion(() => Assert.That(_biome.TryRestoreTile(Planet, Vector2i.Zero), Is.False));
    }

    [Test, RunOnSide(Side.Server)]
    [Description("The zone layer takes tiles, entities and decals from the template of the zone.")]
    public void ZoneTemplateIsPickedByDistance()
    {
        var bounds = new Box2i(0, 0, 10, 10);
        var layers = new List<IBiomeLayer>
        {
            new BiomeZoneLayer
            {
                Bounds = bounds,
                Zones = new List<BiomeZone>
                {
                    new() { ID = "Inner", MaxDistance = 5f, Biome = MixedTemplate },
                    new() { ID = "Outer", MaxDistance = 20f, Biome = SteelTemplate },
                },
            },
        };

        using (Assert.EnterMultipleScope())
        {
            Assert.That(BiomeZoneLayer.GetDistance(bounds, new Vector2(5f, 5f)), Is.Zero);
            Assert.That(BiomeZoneLayer.GetDistance(bounds, new Vector2(-3f, 5f)), Is.EqualTo(3f).Within(0.001f));
            Assert.That(BiomeZoneLayer.GetDistance(bounds, new Vector2(13f, 14f)), Is.EqualTo(5f).Within(0.001f));
        }

        foreach (var tile in Tiles(bounds.Enlarged(24)))
        {
            var distance = BiomeZoneLayer.GetDistance(bounds, tile + Vector2Helpers.Half);
            var expected = distance switch
            {
                <= 5f => GetLayers(MixedTemplate),
                <= 20f => GetLayers(SteelTemplate),
                _ => new List<IBiomeLayer>(),
            };

            Assert.That(Describe(layers, tile), Is.EqualTo(Describe(expected, tile)), $"Wrong terrain at {tile}.");
        }
    }

    [Test, RunOnSide(Side.Server)]
    [Description("Distortion bends the border between zones, without it the border is straight.")]
    public void DistortionBendsZoneBorder()
    {
        var noise = new FastNoiseLite(1);
        noise.SetFrequency(0.05f);

        var layer = new BiomeZoneLayer
        {
            Bounds = new Box2i(0, 0, 200, 1),
            Noise = noise,
            Zones = new List<BiomeZone>
            {
                new() { ID = "Inner", MaxDistance = 10f, Biome = MixedTemplate },
                new() { ID = "Outer", Biome = SteelTemplate },
            },
        };

        // Центры этих тайлов лежат на полтайла дальше границы.
        var border = Tiles(new Box2i(0, 11, 200, 12)).ToList();

        Assert.That(border.Select(tile => _biome.GetZone(layer, tile, Seed)?.ID), Is.All.EqualTo("Outer"));

        layer.Distortion = 4f;
        Assert.That(border.Select(tile => _biome.GetZone(layer, tile, Seed)?.ID).Distinct().Count(), Is.EqualTo(2));
    }

    [Test, RunOnSide(Side.Server)]
    [Description("A vein replaces rock and never blocks a passage, a clearing removes both rock and decals.")]
    public void VeinsStayInsideRock()
    {
        var rocks = 0;

        foreach (var tile in Tiles(Home))
        {
            var rock = GetEntity(GetLayers(RockTemplate), tile);
            if (rock != null)
                rocks++;

            var cleared = GetLayers(ClearedTemplate);

            Assert.That(GetEntity(GetLayers(VeinTemplate), tile), Is.EqualTo(rock == null ? null : Lava), $"{tile}");
            Assert.That(GetEntity(cleared, tile), Is.Null, $"Rock stands in a clearing at {tile}.");
            Assert.That(_biome.TryGetDecals(tile, cleared, Seed, NoGrid, out _), Is.False, $"Decal at {tile}.");
        }

        Assert.That(rocks, Is.InRange(1, Home.Area - 1));
    }

    [Test, RunOnSide(Side.Server)]
    [Description("Cached noise belongs to one map seed.")]
    public void MapSeedsDoNotMix()
    {
        var layers = GetLayers(MixedTemplate);
        var first = Read(1);

        Assert.That(Read(2), Is.Not.EqualTo(first));
        Assert.That(Read(1), Is.EqualTo(first));

        List<string> Read(int seed)
        {
            return Tiles(Home).Select(tile => Describe(layers, tile, seed)).ToList();
        }
    }

    private async Task CreateMap(bool streaming, bool initialized = true)
    {
        await Server.WaitPost(() =>
        {
            _mapUid = _map.CreateMap(initialized);
            _biome.EnsurePlanet(_mapUid, SProtoMan.Index<BiomeTemplatePrototype>(MixedTemplate), Seed);

            if (streaming)
                SEntMan.EnsureComponent<BiomeStreamingComponent>(_mapUid).UnloadDelay = TimeSpan.Zero;

            _viewer = SEntMan.SpawnEntity(null, new EntityCoordinates(_mapUid, 0.5f, 0.5f));
        });
    }

    private Task SetViewer(EntityUid? viewer)
    {
        return Server.WaitPost(() => Server.PlayerMan.SetAttachedEntity(ServerSession, viewer));
    }

    /// <summary>
    /// Ставит наблюдателя и ждёт, пока вокруг него загрузится всё.
    /// </summary>
    private async Task Enter()
    {
        await SetViewer(_viewer);
        await RunSeconds(1);
    }

    /// <summary>
    /// Убирает наблюдателя и ждёт, пока карта опустеет. Постепенная выгрузка занимает до трёх секунд.
    /// </summary>
    private async Task Leave()
    {
        await SetViewer(null);
        await RunSeconds(4);
    }

    private bool IsLoaded(Box2i area)
    {
        return _biome.IsAreaLoaded(Planet, area);
    }

    private int CountLoadedChunks()
    {
        return Tiles(LoadRange)
            .Where(tile => tile.X % ChunkSize == 0 && tile.Y % ChunkSize == 0)
            .Count(chunk => IsLoaded(new Box2i(chunk, chunk + ChunkSize)));
    }

    private void AssertBare(List<Vector2i> tiles)
    {
        foreach (var tile in tiles)
        {
            var decals = _decals.GetDecalsIntersecting(_mapUid, Box2.CenteredAround(tile, new Vector2(0.5f, 0.5f)));

            Assert.That(_map.GetTileRef(_mapUid, Planet.Comp2, tile).Tile.IsEmpty, Is.False, $"No ground at {tile}.");
            Assert.That(GetAnchored(tile), Is.Null, $"Something stands at {tile}.");
            Assert.That(_biome.IsBiomeTileFree(Planet, tile), Is.True, $"{tile} must be free.");
            Assert.That(decals, Is.Empty, $"A biome decal lies at {tile}.");
        }
    }

    private List<Vector2i> FindTiles(string prototype)
    {
        return Tiles(Home).Where(tile => GetPrototype(tile) == prototype).ToList();
    }

    private EntityUid? GetAnchored(Vector2i tile)
    {
        _map.GetAnchoredEntities(_mapUid, Planet.Comp2, tile).MoveNext(out var ent);
        return ent;
    }

    private string? GetPrototype(Vector2i tile)
    {
        return GetAnchored(tile) is { } ent ? SComp<MetaDataComponent>(ent).EntityPrototype?.ID : null;
    }

    private List<IBiomeLayer> GetLayers(string template)
    {
        return SProtoMan.Index<BiomeTemplatePrototype>(template).Layers;
    }

    private string? GetEntity(List<IBiomeLayer> layers, Vector2i tile, int seed = Seed)
    {
        if (!_biome.TryGetTile(tile, layers, seed, NoGrid, out var ground))
            return null;

        _biome.TryGetEntity(tile, layers, ground.Value, seed, NoGrid, out var entity);
        return entity;
    }

    private string Describe(List<IBiomeLayer> layers, Vector2i tile, int seed = Seed)
    {
        _biome.TryGetTile(tile, layers, seed, NoGrid, out var ground);
        _biome.TryGetDecals(tile, layers, seed, NoGrid, out var decals);
        return $"tile {ground?.TypeId}, entity {GetEntity(layers, tile, seed)}, decals {decals?.Count}";
    }

    private static IEnumerable<Vector2i> Tiles(Box2i area)
    {
        for (var x = area.Left; x < area.Right; x++)
        {
            for (var y = area.Bottom; y < area.Top; y++)
            {
                yield return new Vector2i(x, y);
            }
        }
    }
}
