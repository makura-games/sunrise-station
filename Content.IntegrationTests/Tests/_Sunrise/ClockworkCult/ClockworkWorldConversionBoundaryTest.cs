using System;
using System.Collections.Generic;
using Content.Server._Sunrise.WorldConversion;
using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared._Sunrise.WorldConversion;
using Content.Shared.Maps;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._Sunrise.ClockworkCult;

[TestFixture]
public sealed class ClockworkWorldConversionBoundaryTest
{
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

- type: worldConversionMap
  id: SunriseTestMultipleConversionPolicy
  parentConversionPriority: [AirlockGlass, Airlock]
  protectedPrototypes: [SunriseTestPolicyProtected, SunriseTestPolicyNearProtection]
  protectionExceptions: [SunriseTestPolicyException]
  entityConversions:
    SunriseTestPolicyBase: SunriseTestPolicyResult
    Airlock: SunriseTestPolicyResult
    AirlockGlass: SunriseTestPolicyGlassResult
    SunriseTestPolicyDirect: SunriseTestPolicyDirectResult

- type: entity
  id: SunriseTestPolicyResult

- type: entity
  id: SunriseTestPolicyGlassResult

- type: entity
  id: SunriseTestPolicyDirectResult

- type: entity
  id: SunriseTestPolicyBase
  abstract: true

- type: entity
  id: SunriseTestPolicyProtected
  abstract: true
  parent: SunriseTestPolicyBase

- type: entity
  id: SunriseTestPolicyException
  abstract: true
  parent: SunriseTestPolicyProtected

- type: entity
  id: SunriseTestPolicyNearException
  parent: SunriseTestPolicyException

- type: entity
  id: SunriseTestPolicyNearProtection
  parent: SunriseTestPolicyException

- type: entity
  id: SunriseTestPolicyTieAB
  parent: [SunriseTestPolicyException, SunriseTestPolicyProtected]

- type: entity
  id: SunriseTestPolicyTieBA
  parent: [SunriseTestPolicyProtected, SunriseTestPolicyException]

- type: entity
  id: SunriseTestPolicyPriorityAB
  parent: [Airlock, AirlockGlass]

- type: entity
  id: SunriseTestPolicyPriorityBA
  parent: [AirlockGlass, Airlock]

- type: entity
  id: SunriseTestPolicyDirect
  parent: [Airlock, AirlockGlass]
""";


    [TestCase("SunriseTestPolicyDirect", "SunriseTestPolicyDirectResult", true)]
    [TestCase("SunriseTestPolicyPriorityAB", "SunriseTestPolicyGlassResult", true)]
    [TestCase("SunriseTestPolicyPriorityBA", "SunriseTestPolicyGlassResult", true)]
    [TestCase("SunriseTestPolicyNearException", "SunriseTestPolicyResult", true)]
    [TestCase("SunriseTestPolicyNearProtection", "SunriseTestPolicyNearProtection", false)]
    [TestCase("SunriseTestPolicyTieAB", "SunriseTestPolicyTieAB", false)]
    [TestCase("SunriseTestPolicyTieBA", "SunriseTestPolicyTieBA", false)]
    public async Task MultipleInheritanceHonorsConversionPolicy(string sourceId, string expectedId, bool converted)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid source = default;
        await server.WaitPost(() =>
        {
            ClockworkTestSetup.EnsureFloor(server.System<SharedMapSystem>(),
                server.ResolveDependency<ITileDefinitionManager>(), map.Grid, map.GridCoords, 3);
            source = em.SpawnEntity(sourceId, map.GridCoords);
        });
        await pair.RunTicksSync(2);
        await server.WaitPost(() => server.System<WorldConversionSystem>().ConvertArea(
            map.GridCoords, 2f, "SunriseTestMultipleConversionPolicy", playEffect: false, ignoreChance: true));
        await pair.RunTicksSync(2);
        await server.WaitAssertion(() =>
        {
            Assert.That(em.EntityExists(source), Is.EqualTo(!converted));
            var matches = em.EntityQueryEnumerator<MetaDataComponent, TransformComponent>();
            var count = 0;
            while (matches.MoveNext(out _, out var metadata, out var transform))
            {
                if (transform.GridUid == map.Grid.Owner && metadata.EntityPrototype?.ID == expectedId)
                    count++;
            }
            Assert.That(count, Is.EqualTo(1), "Должен сохраниться источник либо появиться ровно один результат выбранной политики.");
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public void WorkBudgetHasDeterministicStepLimit()
    {
        var budget = new WorldConversionWorkBudget(4, double.PositiveInfinity);
        for (var i = 0; i < 4; i++)
            Assert.That(budget.TrySpend(), Is.True);
        Assert.That(budget.TrySpend(), Is.False);
        Assert.That(budget.SpentSteps, Is.EqualTo(4));
        Assert.That(new WorldConversionWorkBudget(4, 0).TrySpend(), Is.False);
    }

    [Test]
    public async Task CultAdapterResumesInsideTheProvidedBudget()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        await server.WaitPost(() =>
        {
            for (var i = 0; i < 600; i++)
                em.SpawnEntity("SunriseTestWaveEffectCandidate", map.GridCoords);
            em.EventBus.RaiseEvent(EventSource.Local, new WorldConversionWaveStartedEvent("ClockworkWorldConversion",
                map.MapId, System.Numerics.Vector2.Zero, 0f, 10f, 1f, false));
            var pending = true;
            var passes = 0;
            while (pending && passes < 100)
            {
                var budget = new WorldConversionWorkBudget(32, double.PositiveInfinity);
                var advanced = new WorldConversionWaveAdvancedEvent("ClockworkWorldConversion",
                    map.MapId, System.Numerics.Vector2.Zero, 100f, true, budget);
                em.EventBus.RaiseEvent(EventSource.Local, advanced);
                Assert.That(budget.SpentSteps, Is.InRange(1, 32));
                pending = advanced.HasPendingWork;
                passes++;
            }
            Assert.That(passes, Is.GreaterThan(1));
            Assert.That(pending, Is.False);
            em.EventBus.RaiseEvent(EventSource.Local, new WorldConversionWaveStoppedEvent());
        });
        await pair.CleanReturnAsync();
    }

    [TestCase(19f)]
    [TestCase(0.35f)]
    public async Task LargeWaveSharesBudgetAndResumesChildrenAndRing(float duration)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        var maps = server.System<SharedMapSystem>();
        var conversion = server.System<WorldConversionSystem>();
        var transform = server.System<SharedTransformSystem>();
        var tiles = server.ResolveDependency<ITileDefinitionManager>();
        var steel = new Tile(((ContentTileDefinition) tiles["FloorSteel"]).TileId);
        var wood = ((ContentTileDefinition) tiles["FloorWood"]).TileId;
        var sources = new List<EntityUid>();

        await server.WaitPost(() =>
        {
            var floor = new List<(Vector2i, Tile)>();
            for (var x = -24; x < 24; x++)
            for (var y = -24; y < 24; y++)
                floor.Add((new Vector2i(x, y), steel));
            maps.SetTiles(map.Grid, map.Grid.Comp, floor);
            for (var i = 0; i < 600; i++)
                sources.Add(em.SpawnEntity("SunriseTestConversionSource", map.GridCoords));

            conversion.StartStationConversionWave(map.MapId, transform.GetWorldPosition(map.Grid),
                "SunriseTestNeutralWorldConversion", duration);
            Assert.That(maps.GetTileRef(map.Grid, Vector2i.Zero).Tile, Is.EqualTo(steel));
            conversion.Update(0.04f);
            Assert.That(conversion.HasPendingConversions, Is.True);
            Assert.That(conversion.LastUpdateWorkSteps, Is.InRange(0, 512));
            Assert.That(maps.GetTileRef(map.Grid, Vector2i.Zero).Tile, Is.EqualTo(steel));
        });

        var pending = true;
        var measuredTicks = 0;
        var maxSteps = 0;
        var totalMilliseconds = 0.0;
        var maxMilliseconds = 0.0;
        for (var tick = 0; tick < 1000 && pending; tick++)
        {
            await server.WaitPost(() => em.SpawnEntity(null, map.GridCoords));
            await pair.RunTicksSync(1);
            await server.WaitAssertion(() =>
            {
                Assert.That(conversion.LastUpdateWorkSteps, Is.InRange(0, 512));
                measuredTicks++;
                maxSteps = Math.Max(maxSteps, conversion.LastUpdateWorkSteps);
                totalMilliseconds += conversion.LastUpdateElapsedMilliseconds;
                maxMilliseconds = Math.Max(maxMilliseconds, conversion.LastUpdateElapsedMilliseconds);
                pending = conversion.HasPendingConversions;
            });
        }

        TestContext.Out.WriteLine($"World conversion duration={duration}s, map=48x48, children=600 + one added per tick, " +
            $"measured ticks={measuredTicks}, total={totalMilliseconds:F3}ms, " +
            $"max tick={maxMilliseconds:F3}ms, max steps={maxSteps}");

        await server.WaitAssertion(() =>
        {
            Assert.That(conversion.HasPendingConversions, Is.False);
            for (var x = -24; x < 24; x++)
            for (var y = -24; y < 24; y++)
                Assert.That(maps.GetTileRef(map.Grid, new Vector2i(x, y)).Tile.TypeId, Is.EqualTo(wood));
            foreach (var source in sources)
                Assert.That(em.EntityExists(source), Is.False);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task SparseGridSkipsEmptyChunksDuringPreparation()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var maps = server.System<SharedMapSystem>();
        var conversion = server.System<WorldConversionSystem>();
        var transform = server.System<SharedTransformSystem>();
        var tiles = server.ResolveDependency<ITileDefinitionManager>();
        var steel = new Tile(((ContentTileDefinition) tiles["FloorSteel"]).TileId);
        var wood = ((ContentTileDefinition) tiles["FloorWood"]).TileId;
        await server.WaitPost(() =>
        {
            map.Grid.Comp.CanSplit = false;
            maps.SetTile(map.Grid, Vector2i.Zero, steel);
            maps.SetTile(map.Grid, new Vector2i(1000, 1000), steel);
            conversion.StartStationConversionWave(map.MapId, transform.GetWorldPosition(map.Grid),
                "SunriseTestNeutralWorldConversion", 19f);
        });

        var frontStarted = false;
        var ticks = 0;
        var totalMilliseconds = 0.0;
        var maxMilliseconds = 0.0;
        while (!frontStarted && ticks < 100)
        {
            await pair.RunTicksSync(1);
            await server.WaitAssertion(() =>
            {
                Assert.That(conversion.LastUpdateWorkSteps, Is.InRange(0, 512));
                totalMilliseconds += conversion.LastUpdateElapsedMilliseconds;
                maxMilliseconds = Math.Max(maxMilliseconds, conversion.LastUpdateElapsedMilliseconds);
                frontStarted = maps.GetTileRef(map.Grid, Vector2i.Zero).Tile.TypeId == wood;
            });
            ticks++;
        }
        TestContext.Out.WriteLine($"Sparse world conversion 1001x1001, ticks to near tile={ticks}, " +
            $"total={totalMilliseconds:F3}ms, max tick={maxMilliseconds:F3}ms");
        await server.WaitAssertion(() => Assert.That(frontStarted, Is.True));
        await server.WaitPost(conversion.ClearPendingConversions);
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task NeutralWaveKeepsCultPolicyAndProtectedEntitiesOut()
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
        EntityUid human = default;
        EntityUid table = default;

        await server.WaitPost(() =>
        {
            maps.SetTile(map.Grid, Vector2i.Zero, steel);
            human = em.SpawnEntity("MobHuman", map.GridCoords);
            table = em.SpawnEntity("TableBrass", map.GridCoords);
            conversion.StartStationConversionWave(
                map.MapId, transform.GetWorldPosition(map.Grid),
                "SunriseTestNeutralWorldConversion", 0.35f, applyEntityEffects: true);
        });

        for (var i = 0; i < 100; i++)
        {
            await pair.RunTicksSync(5);
            var pending = false;
            await server.WaitAssertion(() => pending = conversion.HasPendingConversions);
            if (!pending)
                break;
        }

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
}
