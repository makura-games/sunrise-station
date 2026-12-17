using System.Collections.Generic;
using System.Numerics;
using Content.Server._Sunrise.WorldConversion;
using Content.Shared.Stacks;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._Sunrise.WorldConversion;

[TestFixture]
public sealed class WorldConversionPolicyTest
{
    [TestPrototypes]
    private const string Prototypes = """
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
          protectedPrototypes:
            - WallPlastitaniumIndestructible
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

    [TestCase("SunriseTestPolicyDirect", "SunriseTestPolicyDirectResult", true)]
    [TestCase("SunriseTestPolicyPriorityAB", "SunriseTestPolicyGlassResult", true)]
    [TestCase("SunriseTestPolicyPriorityBA", "SunriseTestPolicyGlassResult", true)]
    [TestCase("SunriseTestPolicyNearException", "SunriseTestPolicyResult", true)]
    [TestCase("SunriseTestPolicyNearProtection", "SunriseTestPolicyNearProtection", false)]
    [TestCase("SunriseTestPolicyTieAB", "SunriseTestPolicyTieAB", false)]
    [TestCase("SunriseTestPolicyTieBA", "SunriseTestPolicyTieBA", false)]
    public async Task MultipleInheritanceHonorsPriorityAndProtectionExceptions(
        string sourceId,
        string expectedId,
        bool converted)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var maps = server.System<SharedMapSystem>();
        var tiles = server.ResolveDependency<ITileDefinitionManager>();
        var conversion = server.System<WorldConversionSystem>();
        var map = await pair.CreateTestMap();
        EntityUid source = default;

        await server.WaitPost(() =>
        {
            SunriseTestHelpers.EnsureFloor(maps, tiles, map.Grid, map.GridCoords, 3, "Plating");
            source = em.SpawnEntity(sourceId, map.GridCoords);
            conversion.ConvertArea(map.GridCoords, 2f, "SunriseTestMultipleConversionPolicy",
                playEffect: false, ignoreChance: true);
        });

        await server.WaitAssertion(() =>
        {
            var existsAfter = !em.Deleted(source) && !em.IsQueuedForDeletion(source);
            Assert.That(existsAfter, Is.EqualTo(!converted), $"Источник {sourceId} обработан неверно.");

            var count = 0;
            var query = em.AllEntityQueryEnumerator<MetaDataComponent, TransformComponent>();
            while (query.MoveNext(out _, out var metadata, out var transform))
            {
                if (transform.GridUid == map.Grid.Owner && metadata.EntityPrototype?.ID == expectedId)
                    count++;
            }
            Assert.That(count, Is.EqualTo(1), $"Ожидался ровно 1 объект {expectedId} для {sourceId}.");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ProtectionInheritsFromParentPrototype()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var maps = server.System<SharedMapSystem>();
        var tiles = server.ResolveDependency<ITileDefinitionManager>();
        var conversion = server.System<WorldConversionSystem>();
        var map = await pair.CreateTestMap();
        EntityUid protectedWall = default, ordinaryWall = default;

        await server.WaitPost(() =>
        {
            SunriseTestHelpers.EnsureFloor(maps, tiles, map.Grid, map.GridCoords, 3, "Plating");
            protectedWall = em.SpawnEntity("SunriseTestProtectedConversionChild", map.GridCoords);
            ordinaryWall = em.SpawnEntity("SunriseTestIndestructibleLookalike", map.GridCoords.Offset(Vector2.UnitX));
        });

        await pair.RunTicksSync(2);

        await server.WaitPost(() =>
            conversion.ConvertArea(map.GridCoords, 3f, "SunriseTestConversionPolicy"));

        await pair.RunTicksSync(2);

        await server.WaitAssertion(() =>
        {
            Assert.That(em.EntityExists(protectedWall), Is.True);
            Assert.That(em.EntityExists(ordinaryWall), Is.False);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ConversionPreservesStackCountAndEjectsMachineContents()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var maps = server.System<SharedMapSystem>();
        var tiles = server.ResolveDependency<ITileDefinitionManager>();
        var containers = server.System<SharedContainerSystem>();
        var conversion = server.System<WorldConversionSystem>();
        var map = await pair.CreateTestMap();
        EntityUid steel = default, machine = default, patient = default;
        var inserted = false;

        await server.WaitPost(() =>
        {
            SunriseTestHelpers.EnsureFloor(maps, tiles, map.Grid, map.GridCoords, 2, "Plating");
            steel = em.SpawnEntity("SunriseTestConversionSteelLargeStack", map.GridCoords);
            server.System<SharedStackSystem>().SetCount((steel, em.GetComponent<StackComponent>(steel)), 37);
            machine = em.SpawnEntity("MedicalScanner", map.GridCoords);
            patient = em.SpawnEntity("MobHuman", map.GridCoords);
            var container = containers.EnsureContainer<Container>(machine, "sunrise-test-patient");
            inserted = containers.Insert(patient, container);
        });

        await pair.RunTicksSync(2);

        await server.WaitPost(() =>
            conversion.ConvertArea(map.GridCoords, 2f, "ClockworkWorldConversion", playEffect: false));

        await pair.RunTicksSync(2);

        await server.WaitAssertion(() =>
        {
            Assert.That(inserted, Is.True);
            Assert.That(em.EntityExists(steel), Is.False);
            Assert.That(em.EntityExists(machine), Is.False);
            Assert.That(em.EntityExists(patient), Is.True);
            Assert.That(containers.IsEntityInContainer(patient), Is.False);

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
}
