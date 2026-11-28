using Content.Server._Sunrise.WorldConversion;
using Content.Shared._Sunrise.ClockworkCult.Components;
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
""";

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
