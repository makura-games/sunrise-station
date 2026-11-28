using System.Numerics;
using Content.Shared._Sunrise.RadialConstruction;
using Robust.Shared.Map;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;
using ServerUserInterfaceSystem = Robust.Server.GameObjects.UserInterfaceSystem;

namespace Content.IntegrationTests.Tests._Sunrise.ClockworkCult;

[TestFixture]
public sealed class ClockworkWave3QuotaTest
{
    [TestPrototypes]
    private const string Prototypes = """
- type: radialStructureRecipe
  id: SunriseTestWave3Quota
  category: ClockworkWave3Test
  name: clockwork-structure-cogscarab-fabricator
  resultConstruction: SunriseTestWave3Construction
  resultPrototype: SunriseCogscarabFabricator
  maxCountPerMap: 1
  icon:
    sprite: _Sunrise/ClockworkCult/Structures/structures.rsi
    state: fabricator

- type: construction
  id: SunriseTestWave3Construction
  parent: SunriseCogscarabFabricator
  hide: true
""";

    [Test]
    public async Task OpenMenuTracksQuotaAndMapChanges()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var radial = server.System<RadialConstructionSystem>();
        var ui = server.System<ServerUserInterfaceSystem>();
        var first = await pair.CreateTestMap();
        var second = await pair.CreateTestMap();
        EntityUid source = default;
        EntityUid user = default;
        EntityUid structure = default;
        ProtoId<RadialStructureRecipePrototype> recipe = "SunriseTestWave3Quota";

        await server.WaitPost(() =>
        {
            user = em.SpawnEntity("MobHuman", first.GridCoords);
            source = em.SpawnEntity(null, new EntityCoordinates(user, Vector2.Zero));
            var builder = em.EnsureComponent<RadialBuilderMaterialComponent>(source);
            builder.Category = "ClockworkWave3Test";
            ui.SetUi(source, RadialConstructionUiKey.Key, new InterfaceData("RadialConstructionBoundUserInterface"));
            Assert.That(radial.TryOpenMenu((source, builder), user), Is.True);
            structure = em.SpawnEntity("SunriseCogscarabFabricator", first.GridCoords);
        });
        await pair.RunTicksSync(2);
        await server.WaitAssertion(() =>
        {
            Assert.That(ui.TryGetUiState<RadialConstructionBoundUserInterfaceState>(source, RadialConstructionUiKey.Key, out var state), Is.True);
            Assert.That(state!.PersonalLimitReachedRecipes[em.GetNetEntity(user)], Does.Contain(recipe));
        });
        await server.WaitPost(() => server.System<SharedTransformSystem>().SetCoordinates(structure, second.GridCoords));
        await pair.RunTicksSync(2);
        await server.WaitAssertion(() =>
        {
            ui.TryGetUiState<RadialConstructionBoundUserInterfaceState>(source, RadialConstructionUiKey.Key, out var state);
            Assert.That(state!.PersonalLimitReachedRecipes[em.GetNetEntity(user)], Does.Not.Contain(recipe));
        });
        await server.WaitPost(() => server.System<SharedTransformSystem>().SetCoordinates(user, second.GridCoords));
        await pair.RunTicksSync(2);
        await server.WaitAssertion(() =>
        {
            ui.TryGetUiState<RadialConstructionBoundUserInterfaceState>(source, RadialConstructionUiKey.Key, out var state);
            Assert.That(state!.PersonalLimitReachedRecipes[em.GetNetEntity(user)], Does.Contain(recipe));
        });
        await server.WaitPost(() => em.DeleteEntity(structure));
        await pair.RunTicksSync(2);
        await server.WaitAssertion(() =>
        {
            ui.TryGetUiState<RadialConstructionBoundUserInterfaceState>(source, RadialConstructionUiKey.Key, out var state);
            Assert.That(state!.PersonalLimitReachedRecipes[em.GetNetEntity(user)], Does.Not.Contain(recipe));
        });
        await pair.CleanReturnAsync();
    }
}
