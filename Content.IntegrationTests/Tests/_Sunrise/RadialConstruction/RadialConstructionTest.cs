using System.Numerics;
using Content.Shared._Sunrise.RadialConstruction;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using ServerUserInterfaceSystem = Robust.Server.GameObjects.UserInterfaceSystem;

namespace Content.IntegrationTests.Tests._Sunrise.RadialConstruction;

[TestFixture]
public sealed class RadialConstructionTest
{
    [TestPrototypes]
    private const string Prototypes = """
        - type: radialStructureRecipe
          id: SunriseTestRadialZeroQuota
          category: SunriseRadialQuotaTest
          name: clockwork-structure-cogscarab-fabricator
          resultConstruction: TableBrass
          resultPrototype: SunriseCogscarabFabricator
          maxCountPerMap: 0
          icon:
            sprite: _Sunrise/ClockworkCult/Structures/structures.rsi
            state: fabricator

        - type: radialStructureRecipe
          id: SunriseTestRadialQuotaOne
          category: SunriseRadialQuotaTest
          name: clockwork-structure-cogscarab-fabricator
          resultConstruction: SunriseTestRadialQuotaOneConstruction
          resultPrototype: SunriseCogscarabFabricator
          maxCountPerMap: 1
          icon:
            sprite: _Sunrise/ClockworkCult/Structures/structures.rsi
            state: fabricator

        - type: construction
          id: SunriseTestRadialQuotaOneConstruction
          parent: SunriseCogscarabFabricator
          hide: true
        """;

    [Test]
    public async Task ReservationEnforcesMapQuotaAndDisposesCleanly()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var radial = server.System<RadialConstructionSystem>();
        var first = await pair.CreateTestMap();
        var second = await pair.CreateTestMap();
        ProtoId<RadialStructureRecipePrototype> zeroQuota = "SunriseTestRadialZeroQuota";
        var canConstructZero = true;
        var reserved1 = false;
        var reserved2 = false;
        var reserved3WhileFull = true;
        var canCompleteWrongMap = true;
        var canCompleteTargetMap = false;
        var canCompleteWithUnfinished = true;
        var reservedAfterDispose = false;

        await server.WaitPost(() =>
        {
            SunriseTestHelpers.EnsureFloor(server.System<SharedMapSystem>(),
                server.ResolveDependency<ITileDefinitionManager>(), first.Grid, first.GridCoords, 3);
            SunriseTestHelpers.EnsureFloor(server.System<SharedMapSystem>(),
                server.ResolveDependency<ITileDefinitionManager>(), second.Grid, second.GridCoords, 3);
            var user = em.SpawnEntity("MobHuman", first.GridCoords);
            var zeroRecipe = server.ProtoMan.Index(zeroQuota);
            canConstructZero = radial.CanConstruct(user, zeroRecipe, quiet: true);

            reserved1 = radial.TryReserveConstruction(user, "SunriseCogscarabFabricator", second.GridCoords, out var r1);
            using (r1)
            {
                reserved2 = radial.TryReserveConstruction(user, "SunriseCogscarabFabricator", second.GridCoords, out var r2);
                using (r2)
                {
                    reserved3WhileFull = radial.TryReserveConstruction(user, "SunriseCogscarabFabricator", second.GridCoords, out _);
                    canCompleteWrongMap = radial.CanCompleteReservation(r1, first.GridCoords);
                    canCompleteTargetMap = radial.CanCompleteReservation(r1, second.GridCoords);
                    var unfinished = em.SpawnEntity(null, second.GridCoords);
                    radial.TrackUnfinishedConstruction(r2, unfinished);
                    canCompleteWithUnfinished = radial.CanCompleteReservation(r1, second.GridCoords);
                }
            }

            reservedAfterDispose = radial.TryReserveConstruction(user, "SunriseCogscarabFabricator", second.GridCoords, out var r3);
            r3.Dispose();
        });

        await server.WaitAssertion(() =>
        {
            Assert.That(canConstructZero, Is.False);
            Assert.That(reserved1, Is.True);
            Assert.That(reserved2, Is.True);
            Assert.That(reserved3WhileFull, Is.False);
            Assert.That(canCompleteWrongMap, Is.False);
            Assert.That(canCompleteTargetMap, Is.True);
            Assert.That(canCompleteWithUnfinished, Is.False);
            Assert.That(reservedAfterDispose, Is.True);
        });

        await server.WaitPost(() => em.DeleteEntity(first.MapUid));
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task OpenBuiTracksPersonalQuotaAcrossMapChangesAndDeletion()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var radial = server.System<RadialConstructionSystem>();
        var ui = server.System<ServerUserInterfaceSystem>();
        var xform = server.System<SharedTransformSystem>();
        var first = await pair.CreateTestMap();
        var second = await pair.CreateTestMap();
        EntityUid source = default, user = default, structure = default;
        ProtoId<RadialStructureRecipePrototype> quotaOne = "SunriseTestRadialQuotaOne";
        var opened = false;

        await server.WaitPost(() =>
        {
            SunriseTestHelpers.EnsureFloor(server.System<SharedMapSystem>(),
                server.ResolveDependency<ITileDefinitionManager>(), first.Grid, first.GridCoords, 3);
            user = em.SpawnEntity("MobHuman", first.GridCoords);
            source = em.SpawnEntity(null, new EntityCoordinates(user, Vector2.Zero));
            var builder = em.EnsureComponent<RadialBuilderMaterialComponent>(source);
            builder.Category = "SunriseRadialQuotaTest";
            ui.SetUi(source, RadialConstructionUiKey.Key, new InterfaceData("RadialConstructionBoundUserInterface"));
            opened = radial.TryOpenMenu((source, builder), user);
            structure = em.SpawnEntity("SunriseCogscarabFabricator", first.GridCoords);
        });

        await pair.RunTicksSync(2);
        await server.WaitAssertion(() =>
        {
            Assert.That(opened, Is.True);
            Assert.That(ui.TryGetUiState<RadialConstructionBoundUserInterfaceState>(source, RadialConstructionUiKey.Key, out var state), Is.True);
            Assert.That(state!.PersonalLimitReachedRecipes[em.GetNetEntity(user)], Does.Contain(quotaOne));
        });

        await server.WaitPost(() => xform.SetCoordinates(structure, second.GridCoords));
        await pair.RunTicksSync(2);
        await server.WaitAssertion(() =>
        {
            Assert.That(ui.TryGetUiState<RadialConstructionBoundUserInterfaceState>(source, RadialConstructionUiKey.Key, out var state), Is.True);
            Assert.That(state!.PersonalLimitReachedRecipes[em.GetNetEntity(user)], Does.Not.Contain(quotaOne));
        });

        await server.WaitPost(() => xform.SetCoordinates(user, second.GridCoords));
        await pair.RunTicksSync(2);
        await server.WaitAssertion(() =>
        {
            Assert.That(ui.TryGetUiState<RadialConstructionBoundUserInterfaceState>(source, RadialConstructionUiKey.Key, out var state), Is.True);
            Assert.That(state!.PersonalLimitReachedRecipes[em.GetNetEntity(user)], Does.Contain(quotaOne));
        });

        await server.WaitPost(() => em.DeleteEntity(structure));
        await pair.RunTicksSync(2);
        await server.WaitAssertion(() =>
        {
            Assert.That(ui.TryGetUiState<RadialConstructionBoundUserInterfaceState>(source, RadialConstructionUiKey.Key, out var state), Is.True);
            Assert.That(state!.PersonalLimitReachedRecipes[em.GetNetEntity(user)], Does.Not.Contain(quotaOne));
        });

        await server.WaitPost(() => em.DeleteEntity(first.MapUid));
        await pair.CleanReturnAsync();
    }
}
