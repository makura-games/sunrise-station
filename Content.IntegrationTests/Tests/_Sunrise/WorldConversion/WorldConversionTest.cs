using System.Collections.Generic;
using System.Numerics;
using Content.Server._Sunrise.ClockworkCult.GameRule;
using Content.Server._Sunrise.WorldConversion;
using Content.Server.GameTicking;
using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared._Sunrise.WorldConversion;
using Content.Shared.Maps;
using Content.Shared.Stacks;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Sunrise.WorldConversion;

[TestFixture]
public sealed class WorldConversionTest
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

- type: entity
  parent: SheetSteel
  id: SunriseTestConversionSteelLargeStack
  components:
  - type: Stack
    stackType: Steel
    maxCountOverride: 50

- type: entity
  id: SunriseTestProtectedConversionChild
  parent: WallPlastitaniumIndestructible
  components:
  - type: Damageable

- type: entity
  id: SunriseTestIndestructibleLookalike
  parent: WallSolid

- type: worldConversionMap
  id: SunriseTestConversionPolicy
  protectedPrototypes: [WallPlastitaniumIndestructible]
  wallConversionChance: 1
  wallConversions:
    BaseWall: WallClock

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

    private static void EnsureFloor(SharedMapSystem maps, ITileDefinitionManager tiles,
        Entity<MapGridComponent> grid, EntityCoordinates center, int radius, string floorId = "Plating")
    {
        var tile = new Tile(tiles[floorId].TileId);
        var origin = maps.CoordinatesToTile(grid.Owner, grid.Comp, center);
        for (var x = -radius; x <= radius; x++)
        for (var y = -radius; y <= radius; y++)
            maps.SetTile(grid.Owner, grid.Comp, origin + new Vector2i(x, y), tile);
    }

    /// <summary>
    /// Проверяет множественное наследование политик конверсии, защиту по предку и сохранение стеков/содержимого машин.
    /// </summary>
    [Test]
    public async Task ConversionPolicyHonorsInheritanceProtectionAndPreservesContentsTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var maps = server.System<SharedMapSystem>();
        var tiles = server.ResolveDependency<ITileDefinitionManager>();
        var conversion = server.System<WorldConversionSystem>();
        var map = await pair.CreateTestMap();

        var cases = new (string SourceId, string ExpectedId, bool Converted)[]
        {
            ("SunriseTestPolicyDirect", "SunriseTestPolicyDirectResult", true),
            ("SunriseTestPolicyPriorityAB", "SunriseTestPolicyGlassResult", true),
            ("SunriseTestPolicyPriorityBA", "SunriseTestPolicyGlassResult", true),
            ("SunriseTestPolicyNearException", "SunriseTestPolicyResult", true),
            ("SunriseTestPolicyNearProtection", "SunriseTestPolicyNearProtection", false),
            ("SunriseTestPolicyTieAB", "SunriseTestPolicyTieAB", false),
            ("SunriseTestPolicyTieBA", "SunriseTestPolicyTieBA", false),
        };

        var spawned = new List<(EntityUid Source, EntityCoordinates Coords, string ExpectedId, bool Converted)>();
        EntityUid protectedWall = default, ordinaryWall = default, steel = default, machine = default, patient = default;

        await server.WaitPost(() =>
        {
            EnsureFloor(maps, tiles, map.Grid, map.GridCoords, 3);
            foreach (var (sourceId, expectedId, converted) in cases)
            {
                var source = em.SpawnEntity(sourceId, map.GridCoords);
                conversion.ConvertArea(map.GridCoords, 2f, "SunriseTestMultipleConversionPolicy",
                    playEffect: false, ignoreChance: true);

                var existsAfter = !em.Deleted(source) && !em.IsQueuedForDeletion(source);
                Assert.That(existsAfter, Is.EqualTo(!converted), $"Источник {sourceId} обработан неверно.");
                var count = 0;
                var query = em.EntityQueryEnumerator<MetaDataComponent, TransformComponent>();
                var toDelete = new List<EntityUid>();
                while (query.MoveNext(out var uid, out var metadata, out var transform))
                {
                    if (transform.GridUid == map.Grid.Owner && metadata.EntityPrototype?.ID == expectedId)
                    {
                        count++;
                        toDelete.Add(uid);
                    }
                }
                Assert.That(count, Is.EqualTo(1), $"Ожидался ровно 1 объект {expectedId} для {sourceId}.");
                foreach (var uid in toDelete)
                    em.DeleteEntity(uid);
            }

            var inheritCoords = new EntityCoordinates(map.Grid, new Vector2(0, 20));
            EnsureFloor(maps, tiles, map.Grid, inheritCoords, 3);
            protectedWall = em.SpawnEntity("SunriseTestProtectedConversionChild", inheritCoords);
            ordinaryWall = em.SpawnEntity("SunriseTestIndestructibleLookalike", inheritCoords.Offset(Vector2.UnitX));

            var contentsCoords = new EntityCoordinates(map.Grid, new Vector2(20, 20));
            EnsureFloor(maps, tiles, map.Grid, contentsCoords, 2);
            steel = em.SpawnEntity("SunriseTestConversionSteelLargeStack", contentsCoords);
            server.System<SharedStackSystem>().SetCount(steel, 37);
            machine = em.SpawnEntity("MedicalScanner", contentsCoords);
            patient = em.SpawnEntity("MobHuman", contentsCoords);
            var containers = server.System<SharedContainerSystem>();
            var container = containers.EnsureContainer<Container>(machine, "sunrise-test-patient");
            Assert.That(containers.Insert(patient, container), Is.True);
        });

        await pair.RunTicksSync(2);

        await server.WaitPost(() =>
        {
            conversion.ConvertArea(new EntityCoordinates(map.Grid, new Vector2(0, 20)), 3f, "SunriseTestConversionPolicy");
            conversion.ConvertArea(new EntityCoordinates(map.Grid, new Vector2(20, 20)), 2f, "ClockworkWorldConversion",
                playEffect: false);
        });

        await pair.RunTicksSync(2);

        await server.WaitAssertion(() =>
        {
            Assert.That(em.EntityExists(protectedWall), Is.True);
            Assert.That(em.EntityExists(ordinaryWall), Is.False);

            Assert.That(em.EntityExists(steel), Is.False);
            Assert.That(em.EntityExists(machine), Is.False);
            Assert.That(em.EntityExists(patient), Is.True);
            Assert.That(server.System<SharedContainerSystem>().IsEntityInContainer(patient), Is.False);

            var totalBrass = 0;
            var stacks = em.EntityQueryEnumerator<StackComponent, TransformComponent, MetaDataComponent>();
            while (stacks.MoveNext(out _, out var stack, out var xform, out var meta))
            {
                if (xform.GridUid == map.Grid.Owner && meta.EntityPrototype?.ID == "SheetBrass")
                    totalBrass += stack.Count;
            }
            Assert.That(totalBrass, Is.EqualTo(37));
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// Проверяет бюджетное возобновление волны, пропуск изменённых тайлов и отмену активной конверсии.
    /// </summary>
    [Test]
    public async Task ConversionWaveRespectsBudgetChangedTilesAndCancellationTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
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

        await server.WaitPost(() =>
        {
            for (var i = 0; i < 48; i++)
                em.SpawnEntity("SunriseTestWaveEffectCandidate", map.GridCoords);

            em.EventBus.RaiseEvent(EventSource.Local, new WorldConversionWaveStartedEvent(
                "ClockworkWorldConversion", map.MapId, Vector2.Zero, 0f, 10f, 1f, false));
            var pending = true;
            var passes = 0;
            while (pending && passes < 50)
            {
                var budget = new WorldConversionWorkBudget(16, double.PositiveInfinity);
                var advanced = new WorldConversionWaveAdvancedEvent(
                    "ClockworkWorldConversion", map.MapId, Vector2.Zero, 100f, true, budget);
                em.EventBus.RaiseEvent(EventSource.Local, advanced);
                Assert.That(budget.SpentSteps, Is.InRange(1, 16));
                pending = advanced.HasPendingWork;
                passes++;
            }

            Assert.That(passes, Is.GreaterThan(1));
            Assert.That(pending, Is.False);
            em.EventBus.RaiseEvent(EventSource.Local, new WorldConversionWaveStoppedEvent());

            for (var x = 0; x <= 14; x++)
            for (var y = 0; y < 4; y++)
                maps.SetTile(map.Grid, new Vector2i(x, y), steel);

            conversion.StartStationConversionWave(
                map.MapId, transform.GetWorldPosition(map.Grid), "ClockworkWorldConversion", 0.6f);
        });

        await pair.RunSeconds(0.15f);

        await server.WaitPost(() =>
        {
            maps.SetTile(map.Grid, removed, Tile.Empty);
            maps.SetTile(map.Grid, replaced, replacement);
        });

        for (var i = 0; i < 40; i++)
        {
            await pair.RunTicksSync(3);
            var pending = false;
            await server.WaitAssertion(() => pending = conversion.HasPendingConversions);
            if (!pending)
                break;
        }

        await server.WaitAssertion(() =>
        {
            Assert.That(conversion.HasPendingConversions, Is.False);
            Assert.That(maps.GetTileRef(map.Grid, removed).Tile.IsEmpty, Is.True);
            Assert.That(maps.GetTileRef(map.Grid, replaced).Tile, Is.EqualTo(replacement));
            Assert.That(maps.GetTileRef(map.Grid, Vector2i.Zero).Tile.TypeId, Is.EqualTo(brass));
        });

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

    /// <summary>
    /// Проверяет изоляцию нейтральной волны конверсии и отказ от эффектов при непринятой/остановленной волне.
    /// </summary>
    [Test]
    public async Task NeutralConversionWaveIsolatesCultPolicyAndEffectsTest()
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
        EntityUid human = default, table = default, ruleUid = default;

        await server.WaitPost(() =>
        {
            maps.SetTile(map.Grid, Vector2i.Zero, steel);
            human = em.SpawnEntity("MobHuman", map.GridCoords);
            table = em.SpawnEntity("TableBrass", map.GridCoords);
            conversion.StartStationConversionWave(
                map.MapId, transform.GetWorldPosition(map.Grid),
                "SunriseTestNeutralWorldConversion", 0.35f, applyEntityEffects: true);
        });

        for (var i = 0; i < 40; i++)
        {
            await pair.RunTicksSync(3);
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

        // Проверяем, что остановленная или чужая волна не применяет эффекты культа.
        await server.WaitPost(() =>
        {
            var ticker = server.System<GameTicker>();
            ruleUid = ticker.AddGameRule(RulePrototype);
            ticker.StartGameRule(ruleUid);
            var rule = em.GetComponent<ClockworkCultRuleComponent>(ruleUid);
            var center = transform.ToMapCoordinates(map.GridCoords).Position;

            em.EventBus.RaiseEvent(EventSource.Local, new WorldConversionWaveStartedEvent(
                "ClockworkWorldConversion", map.MapId, center, 0, 4, 1, false));
            em.EventBus.RaiseEvent(EventSource.Local, new WorldConversionWaveStoppedEvent());
            rule.ConversionMap = "SunriseTestConversionPolicy";
            em.EventBus.RaiseEvent(EventSource.Local, new WorldConversionWaveStartedEvent(
                "ClockworkWorldConversion", map.MapId, center, 0, 4, 1, false));
            em.EventBus.RaiseEvent(EventSource.Local, new WorldConversionWaveAdvancedEvent(
                "ClockworkWorldConversion", map.MapId, center, 16, true, new WorldConversionWorkBudget(10000, 10000)));
        });

        await pair.RunTicksSync(3);

        await server.WaitAssertion(() =>
            Assert.That(em.HasComponent<ClockworkBrassPetrifiedComponent>(human), Is.False));

        await server.WaitPost(() =>
        {
            em.EventBus.RaiseEvent(EventSource.Local, new WorldConversionWaveStoppedEvent());
            if (em.EntityExists(ruleUid))
            {
                server.System<GameTicker>().EndGameRule(ruleUid);
                em.DeleteEntity(ruleUid);
            }
        });

        await pair.CleanReturnAsync();
    }
}
