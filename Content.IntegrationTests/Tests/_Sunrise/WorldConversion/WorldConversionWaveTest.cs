using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Client._Sunrise.Effects;
using Content.IntegrationTests.Pair;
using Content.Server._Sunrise.WorldConversion;
using Content.Server.Decals;
using Content.Server.GameTicking;
using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared._Sunrise.Effects;
using Content.Shared._Sunrise.EntityConditions;
using Content.Shared._Sunrise.EntityEffects.Effects;
using Content.Shared._Sunrise.EntityEffects.Effects.Transform;
using Content.Shared._Sunrise.WorldConversion;
using Content.Shared.Decals;
using Content.Shared.EntityEffects;
using Content.Shared.EntityEffects.Effects.EntitySpawning;
using Content.Shared.Maps;
using Content.Shared.Whitelist;
using Robust.Client.Graphics;
using Robust.Shared.GameObjects;
using Robust.Shared.GameStates;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Sunrise.WorldConversion;

[TestFixture]
public sealed class WorldConversionWaveTest
{
    private static readonly EntProtoId RulePrototype = "ClockworkCult";

    [TestPrototypes]
    private const string Prototypes = """
        - type: worldConversionMap
          id: SunriseTestNeutralWorldConversion
          defaultFloorTile: FloorWood
          protectedPrototypes: [TableBrass]
          entityConversions:
            TableBrass: ChairBrass
            SunriseTestConversionSource: SunriseTestConversionTarget

        - type: entity
          id: SunriseTestConversionSource

        - type: entity
          id: SunriseTestConversionTarget

        - type: entity
          id: SunriseTestWaveEffectCandidate
          components:
          - type: MobState
        """;

    [Test]
    public async Task WaveRequestEventClonesSettingsAndRejectsInvalidOrOverlappingWaves()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var maps = server.System<SharedMapSystem>();
        var tiles = server.ResolveDependency<ITileDefinitionManager>();
        var transform = server.System<SharedTransformSystem>();
        var conversion = server.System<WorldConversionSystem>();
        var map = await pair.CreateTestMap();
        var wood = tiles["FloorWood"].TileId;
        var steel = tiles["FloorSteel"].TileId;
        WorldConversionWaveRequestedEvent request = null!;
        var overlappingStarted = true;
        var nanStarted = true;

        await server.WaitPost(() =>
        {
            SunriseTestHelpers.EnsureFloor(maps, tiles, map.Grid, map.GridCoords, 3, "FloorSteel");
            var center = maps.GridTileToLocal(map.Grid, map.Grid.Comp, Vector2i.Zero);
            em.SpawnEntity("SunriseTestWaveEffectCandidate", center);
            var spawn = new SpawnEntity
            {
                Entity = "Paper",
                Conditions = [new SunriseWhitelistCondition
                {
                    Whitelist = new EntityWhitelist { Components = ["MobState"] },
                }],
            };
            var settings = new WorldConversionWaveSettings
            {
                Radius = 1.25f,
                Duration = 0.6f,
                Effects = [spawn],
                Visual = new SunriseWaveVisualProfile { CrestColor = Color.Purple },
            };
            request = new WorldConversionWaveRequestedEvent(center, "SunriseTestNeutralWorldConversion", settings);
            em.EventBus.RaiseEvent(EventSource.Local, request);
            overlappingStarted = conversion.TryStartWave(transform.ToMapCoordinates(center),
                "SunriseTestNeutralWorldConversion", new WorldConversionWaveSettings { Radius = 2 });
            nanStarted = conversion.TryStartWave(transform.ToMapCoordinates(center),
                "SunriseTestNeutralWorldConversion", new WorldConversionWaveSettings { Radius = float.NaN });
            // Изменение настроек после старта не должно менять уже принятую волну.
            settings.Radius = 10;
            spawn.Number = 100;
        });

        await server.WaitAssertion(() =>
        {
            Assert.That(request.Started, Is.True);
            Assert.That(overlappingStarted, Is.False);
            Assert.That(nanStarted, Is.False);
            Assert.That(conversion.HasPendingConversions, Is.True);
        });

        await RunWaveToCompletion(pair, conversion);

        await server.WaitAssertion(() =>
        {
            Assert.That(maps.GetTileRef(map.Grid, new Vector2i(2, 0)).Tile.TypeId, Is.EqualTo(steel));
            Assert.That(maps.GetTileRef(map.Grid, Vector2i.Zero).Tile.TypeId, Is.EqualTo(wood));
            var papers = 0;
            var query = em.AllEntityQueryEnumerator<MetaDataComponent, TransformComponent>();
            while (query.MoveNext(out _, out var meta, out var xform))
            {
                if (xform.MapID == map.MapId && meta.EntityPrototype?.ID == "Paper")
                    papers++;
            }
            Assert.That(papers, Is.EqualTo(1));
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task WaveRespectsExactRadiusAndAppliesEntityEffects()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var maps = server.System<SharedMapSystem>();
        var tiles = server.ResolveDependency<ITileDefinitionManager>();
        var transform = server.System<SharedTransformSystem>();
        var conversion = server.System<WorldConversionSystem>();
        var map = await pair.CreateTestMap();
        var wood = tiles["FloorWood"].TileId;
        var steel = tiles["FloorSteel"].TileId;
        EntityUid inside = default, outside = default;
        var started = false;

        await server.WaitPost(() =>
        {
            SunriseTestHelpers.EnsureFloor(maps, tiles, map.Grid, map.GridCoords, 3, "FloorSteel");
            var center = maps.GridTileToLocal(map.Grid, map.Grid.Comp, Vector2i.Zero);
            inside = em.SpawnEntity("SunriseTestConversionSource", center);
            outside = em.SpawnEntity("SunriseTestConversionSource",
                new EntityCoordinates(map.Grid, center.Position + Vector2.One));
            em.SpawnEntity("SunriseTestWaveEffectCandidate", center);
            em.SpawnEntity("SunriseTestWaveEffectCandidate",
                new EntityCoordinates(map.Grid, center.Position + new Vector2(1.25f, 0)));
            em.SpawnEntity("SunriseTestWaveEffectCandidate",
                new EntityCoordinates(map.Grid, center.Position + new Vector2(1.26f, 0)));
            var settings = new WorldConversionWaveSettings
            {
                Radius = 1.25f,
                Duration = 0.6f,
                Effects = [new SpawnEntity
                {
                    Entity = "Paper",
                    Conditions = [new SunriseWhitelistCondition
                    {
                        Whitelist = new EntityWhitelist { Components = ["MobState"] },
                    }],
                }],
            };
            started = conversion.TryStartWave(transform.ToMapCoordinates(center),
                "SunriseTestNeutralWorldConversion", settings);
        });

        await server.WaitAssertion(() => Assert.That(started, Is.True));
        await RunWaveToCompletion(pair, conversion);

        await server.WaitAssertion(() =>
        {
            Assert.That(em.Deleted(inside) || em.IsQueuedForDeletion(inside), Is.True);
            Assert.That(em.Deleted(outside), Is.False);
            Assert.That(maps.GetTileRef(map.Grid, Vector2i.Zero).Tile.TypeId, Is.EqualTo(wood));
            Assert.That(maps.GetTileRef(map.Grid, new Vector2i(1, 0)).Tile.TypeId, Is.EqualTo(wood));
            Assert.That(maps.GetTileRef(map.Grid, Vector2i.One).Tile.TypeId, Is.EqualTo(steel));

            var papers = 0;
            var query = em.AllEntityQueryEnumerator<MetaDataComponent, TransformComponent>();
            while (query.MoveNext(out _, out var meta, out var xform))
            {
                if (xform.MapID == map.MapId && meta.EntityPrototype?.ID == "Paper")
                    papers++;
            }
            Assert.That(papers, Is.EqualTo(2));
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Обычная волна доставляет экранный эффект игроку и освобождает клиентский оверлей после импульса.</summary>
    [TestCase(false)]
    [TestCase(true)]
    public async Task WaveDeliversAndClearsScreenPulsePresentation(bool onStart)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        var conversion = server.System<WorldConversionSystem>();
        var originalBody = pair.Player!.AttachedEntity;
        var started = false;

        try
        {
            await server.WaitPost(() =>
            {
                var maps = server.System<SharedMapSystem>();
                SunriseTestHelpers.EnsureFloor(maps, server.ResolveDependency<ITileDefinitionManager>(), map.Grid, map.GridCoords, 3);
                var player = em.SpawnEntity("MobHuman",
                    onStart ? map.GridCoords.Offset(new Vector2(3, 0)) : map.GridCoords);
                server.PlayerMan.SetAttachedEntity(pair.Player, player);
                EntityEffect[] presentation = [new SunriseScreenPulse
                {
                    Shader = "GreyscaleFullscreen",
                    Duration = 1,
                    ShakeAmplitude = 0.2f,
                }];
                var settings = new WorldConversionWaveSettings
                {
                    Duration = 2,
                    Radius = 2,
                    StartPlayerEffects = onStart ? presentation : [],
                    PlayerEffects = onStart ? [] : presentation,
                };
                started = conversion.TryStartWave(
                    server.System<SharedTransformSystem>().ToMapCoordinates(map.GridCoords),
                    "SunriseHumanoidWaveConversion", settings);
            });

            await server.WaitAssertion(() => Assert.That(started, Is.True));
            await pair.RunSeconds(0.3f);
            await pair.Client.WaitAssertion(() =>
                Assert.That(pair.Client.ResolveDependency<IOverlayManager>().HasOverlay<SunriseScreenPulseOverlay>(), Is.True));

            await pair.RunSeconds(2);
            await pair.Client.WaitAssertion(() =>
                Assert.That(pair.Client.ResolveDependency<IOverlayManager>().HasOverlay<SunriseScreenPulseOverlay>(), Is.False));
            await RunWaveToCompletion(pair, conversion);
        }
        finally
        {
            await server.WaitPost(() =>
                server.PlayerMan.SetAttachedEntity(pair.Player,
                    originalBody is { } uid && em.EntityExists(uid) ? uid : null));
        }

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task WaveConvertsTilesEditedAheadOfFront()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var maps = server.System<SharedMapSystem>();
        var conversion = server.System<WorldConversionSystem>();
        var transform = server.System<SharedTransformSystem>();
        var tiles = server.ResolveDependency<ITileDefinitionManager>();
        var map = await pair.CreateTestMap();
        var steel = new Tile(((ContentTileDefinition) tiles["FloorSteel"]).TileId);
        var brass = ((ContentTileDefinition) tiles["FloorBrass"]).TileId;
        var replacement = new Tile(((ContentTileDefinition) tiles["FloorWood"]).TileId);
        var removed = new Vector2i(14, 0);
        var replaced = new Vector2i(13, 0);
        var builtAhead = new Vector2i(6, 1);
        var brassAhead = new Vector2i(7, 1);

        await server.WaitPost(() =>
        {
            for (var x = 0; x <= 14; x++)
            for (var y = 0; y < 4; y++)
                maps.SetTile(map.Grid, new Vector2i(x, y), steel);
            // Эти координаты попадают в просмотренный сектор до прихода фронта, но пока не требуют конверсии.
            maps.SetTile(map.Grid, builtAhead, Tile.Empty);
            maps.SetTile(map.Grid, brassAhead, new Tile(brass));

            conversion.StartStationConversionWave(
                map.MapId, transform.GetWorldPosition(map.Grid), "ClockworkWorldConversion", 0.6f);
        });

        await pair.RunSeconds(0.15f);

        await server.WaitPost(() =>
        {
            maps.SetTile(map.Grid, removed, Tile.Empty);
            maps.SetTile(map.Grid, replaced, replacement);
            maps.SetTile(map.Grid, builtAhead, replacement);
            maps.SetTile(map.Grid, brassAhead, replacement);
        });

        await RunWaveToCompletion(pair, conversion);

        await server.WaitAssertion(() =>
        {
            Assert.That(conversion.HasPendingConversions, Is.False);
            Assert.That(maps.GetTileRef(map.Grid, removed).Tile.IsEmpty, Is.True);
            Assert.That(maps.GetTileRef(map.Grid, replaced).Tile.TypeId, Is.EqualTo(brass));
            Assert.That(maps.GetTileRef(map.Grid, builtAhead).Tile.TypeId, Is.EqualTo(brass));
            Assert.That(maps.GetTileRef(map.Grid, brassAhead).Tile.TypeId, Is.EqualTo(brass));
            Assert.That(maps.GetTileRef(map.Grid, Vector2i.Zero).Tile.TypeId, Is.EqualTo(brass));
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task WaveRespectsTileBudgetAndCleansSparseDecalIds()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var maps = server.System<SharedMapSystem>();
        var conversion = server.System<WorldConversionSystem>();
        var transform = server.System<SharedTransformSystem>();
        var tiles = server.ResolveDependency<ITileDefinitionManager>();
        var decals = server.System<DecalSystem>();
        var map = await pair.CreateTestMap();
        var steel = new Tile(((ContentTileDefinition) tiles["FloorSteel"]).TileId);
        var brass = ((ContentTileDefinition) tiles["FloorBrass"]).TileId;
        var floorBatch = new List<(Vector2i GridIndices, Tile Tile)>();
        const ushort firstId = 49163;
        const ushort lastId = firstId + 255;
        EntityUid chunk = default;
        DecalChunkComponent decalChunk = default!;
        var written = 0;
        var largestBatch = 0;
        var addedRecycled = false;
        ushort recycledId = 0;
        var removedCount = 0;

        await server.WaitPost(() =>
        {
            // На Delta ID декалей доходят до десятков тысяч даже в малонаселённом чанке.
            for (var x = 0; x < 32; x++)
            for (var y = 0; y < 32; y++)
                floorBatch.Add((new Vector2i(x, y), steel));
            maps.SetTiles(map.Grid, floorBatch);
            maps.SetTile(map.Grid, new Vector2i(15, 15), new Tile(brass));

            var chunks = server.System<ChunkEntitySystem>();
            chunk = chunks.GetOrCreateChunk(map.Grid, Vector2i.Zero);
            decalChunk = em.EnsureComponent<DecalChunkComponent>(chunk);
            for (var i = 0; i < 256; i++)
            {
                decalChunk.Decals[(ushort) (firstId + i)] = new Decal
                {
                    Id = "Arrows",
                    Coordinates = new Vector2(i % 16 + 0.5f, i / 16 + 0.5f),
                };
            }
            decalChunk.MaxDecalId = lastId;
            decalChunk.FreeDecalIds = Enumerable.Range(0, firstId)
                .Select(id => (ushort) id).Reverse().ToList();

            conversion.StartStationConversionWave(
                map.MapId, transform.GetWorldPosition(map.Grid), "ClockworkWorldConversion", 0.35f);
            for (var pass = 0; pass < 256 && conversion.HasPendingConversions; pass++)
            {
                conversion.Update(1f);
                written += conversion.LastUpdateTileCount;
                largestBatch = Math.Max(largestBatch, conversion.LastUpdateLargestTileBatch);
            }
        });

        await server.WaitAssertion(() =>
        {
            Assert.That(conversion.HasPendingConversions, Is.False);
            Assert.That(written, Is.EqualTo(1023));
            Assert.That(largestBatch, Is.InRange(1, 256));
            foreach (var (indices, _) in floorBatch)
                Assert.That(maps.GetTileRef(map.Grid, indices).Tile.TypeId, Is.EqualTo(brass));
            Assert.That(decalChunk.Decals.Keys, Is.EquivalentTo(new[] { lastId }));
            Assert.That(decalChunk.FreeDecalIds, Is.Ordered.Descending);
            Assert.That(decalChunk.FreeDecalIds.Count, Is.EqualTo(lastId));
            Assert.That(decalChunk.FreeDecalIds, Does.Contain(firstId));
        });

        await server.WaitPost(() =>
        {
            addedRecycled = decals.TryAddDecal("Arrows", new EntityCoordinates(map.Grid, new Vector2(0.5f)), out var recycled);
            recycledId = recycled.Id;
            removedCount = decals.RemoveDecals(map.Grid, Vector2i.Zero, [recycledId, lastId, lastId, 60000]);
        });

        await server.WaitAssertion(() =>
        {
            Assert.That(addedRecycled, Is.True);
            Assert.That(recycledId, Is.Zero);
            Assert.That(removedCount, Is.EqualTo(2));
            Assert.That(em.HasComponent<DecalChunkComponent>(chunk), Is.False);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ClearPendingConversionsCancelsActiveWave()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var maps = server.System<SharedMapSystem>();
        var conversion = server.System<WorldConversionSystem>();
        var transform = server.System<SharedTransformSystem>();
        var tiles = server.ResolveDependency<ITileDefinitionManager>();
        var map = await pair.CreateTestMap();
        var steel = new Tile(((ContentTileDefinition) tiles["FloorSteel"]).TileId);

        await server.WaitPost(() =>
        {
            maps.SetTile(map.Grid, Vector2i.Zero, steel);
            conversion.StartStationConversionWave(
                map.MapId, transform.GetWorldPosition(map.Grid), "ClockworkWorldConversion", 1f);
            conversion.ClearPendingConversions();
        });

        await pair.RunTicksSync(3);

        await server.WaitAssertion(() =>
        {
            Assert.That(conversion.HasPendingConversions, Is.False);
            Assert.That(maps.GetTileRef(map.Grid, Vector2i.Zero).Tile, Is.EqualTo(steel));
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task NeutralWaveDoesNotApplyCultEffectsOrConvertProtectedPrototypes()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        var maps = server.System<SharedMapSystem>();
        var transform = server.System<SharedTransformSystem>();
        var conversion = server.System<WorldConversionSystem>();
        var tiles = server.ResolveDependency<ITileDefinitionManager>();
        var steel = new Tile(((ContentTileDefinition) tiles["FloorSteel"]).TileId);
        var wood = ((ContentTileDefinition) tiles["FloorWood"]).TileId;
        EntityUid human = default, table = default;

        await server.WaitPost(() =>
        {
            maps.SetTile(map.Grid, Vector2i.Zero, steel);
            human = em.SpawnEntity("MobHuman", map.GridCoords);
            table = em.SpawnEntity("TableBrass", map.GridCoords);
            conversion.StartStationConversionWave(
                map.MapId, transform.GetWorldPosition(map.Grid),
                "SunriseTestNeutralWorldConversion", 0.35f, applyEntityEffects: true);
        });

        await RunWaveToCompletion(pair, conversion);

        await server.WaitAssertion(() =>
        {
            Assert.That(conversion.HasPendingConversions, Is.False);
            Assert.That(maps.GetTileRef(map.Grid, Vector2i.Zero).Tile.TypeId, Is.EqualTo(wood));
            Assert.That(em.EntityExists(table), Is.True);
            Assert.That(em.GetComponent<MetaDataComponent>(table).EntityPrototype!.ID, Is.EqualTo("TableBrass"));
            Assert.That(em.HasComponent<ClockworkBrassPetrifiedComponent>(human), Is.False);
            Assert.That(em.HasComponent<ClockworkCultistComponent>(human), Is.False);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task NeutralWaveRemainsIsolatedAfterStoppedCultWaveInActiveRule()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        var transform = server.System<SharedTransformSystem>();
        var conversion = server.System<WorldConversionSystem>();
        EntityUid human = default, ruleUid = default;
        var cultStarted = false;
        var neutralStarted = false;

        try
        {
            await server.WaitPost(() =>
            {
                human = em.SpawnEntity("MobHuman", map.GridCoords);
                var ticker = server.System<GameTicker>();
                ruleUid = ticker.AddGameRule(RulePrototype);
                ticker.StartGameRule(ruleUid);
                var center = transform.ToMapCoordinates(map.GridCoords);
                cultStarted = conversion.TryStartWaveFromPrototype(center, "SunriseRatvarWave", radius: 4);
                conversion.ClearPendingConversions();
                neutralStarted = conversion.TryStartWave(center, "SunriseTestNeutralWorldConversion",
                    new WorldConversionWaveSettings { Radius = 4, Duration = 0.6f, ApplyEntityEffects = true });
            });

            await server.WaitAssertion(() =>
            {
                Assert.That(cultStarted, Is.True);
                Assert.That(neutralStarted, Is.True);
            });

            await RunWaveToCompletion(pair, conversion);

            await server.WaitAssertion(() =>
            {
                Assert.That(em.HasComponent<ClockworkBrassPetrifiedComponent>(human), Is.False);
                Assert.That(em.HasComponent<ClockworkCultistComponent>(human), Is.False);
            });
        }
        finally
        {
            await server.WaitPost(() =>
            {
                em.EventBus.RaiseEvent(EventSource.Local, new WorldConversionWaveStoppedEvent());
                if (em.EntityExists(ruleUid))
                {
                    server.System<GameTicker>().EndGameRule(ruleUid);
                    em.DeleteEntity(ruleUid);
                }
            });
        }

        await pair.CleanReturnAsync();
    }

    internal static async Task RunWaveToCompletion(TestPair pair, WorldConversionSystem conversion)
    {
        // Верхняя граница — две минуты игрового времени; завершение проверяется каждые десять тиков.
        for (var ticks = 0; ticks < 3600; ticks += 10)
        {
            await pair.RunTicksSync(10);
            var pending = true;
            await pair.Server.WaitAssertion(() => pending = conversion.HasPendingConversions);
            if (!pending)
                return;
        }
        Assert.Fail("Волна не завершилась за 3600 тиков.");
    }
}
