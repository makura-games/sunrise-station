using Content.IntegrationTests.Fixtures;
using Content.Server.GameTicking;
using Content.Server.Station.Components;
using Content.Server.Station.Systems;
using Content.Shared._Sunrise.Pirate;
using Content.Shared.Station.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._Sunrise.Pirates;

/// <summary>
/// Проверяет исключение грида бухты из аномалий и вентиляционных спавнов без запрета остальных событий.
/// </summary>
[NonParallelizable]
public sealed class PirateNonStationGridTest : GameTest
{
    private const string Marker = "SunriseNonStationTestMarker";
    private const string Vent = "SunriseNonStationTestVent";
    private const string NormalRule = "SunriseNonStationTestNormalRule";
    private const string CritterRule = "SunriseNonStationTestCritterRule";
    private const string AnomalyRule = "SunriseNonStationTestAnomalyRule";

    public override PoolSettings PoolSettings => new() { Connected = false };

    [TestPrototypes]
    private const string Prototypes = $"""
- type: entity
  id: {Marker}
- type: entity
  id: {Vent}
  components:
  - type: Transform
    anchored: true
  - type: VentCritterSpawnLocation
- type: entity
  id: {NormalRule}
  components:
  - type: GameRule
  - type: RandomSpawnRule
    prototype: {Marker}
- type: entity
  id: {CritterRule}
  components:
  - type: GameRule
  - type: VentCrittersRule
    entries:
    - id: {Marker}
- type: entity
  id: {AnomalyRule}
  components:
  - type: GameRule
  - type: AnomalySpawnRule
    anomalySpawnerPrototype: {Marker}
""";

    [TestCase(NormalRule, true, 1)]
    [TestCase(CritterRule, true, 0)]
    [TestCase(AnomalyRule, true, 0)]
    [TestCase(NormalRule, false, 1)]
    [TestCase(CritterRule, false, 1)]
    [TestCase(AnomalyRule, false, 1)]
    public async Task OnlyAnomaliesAndVentAnimalsIgnoreNonStationGrid(string prototype, bool pirateBase, int expectedCount)
    {
        var map = await Pair.CreateTestMap();
        EntityUid rule = default;
        try
        {
            await Server.WaitPost(() =>
            {
                var maps = SEntMan.System<SharedMapSystem>();
                for (var x = 0; x < 4; x++)
                for (var y = 0; y < 2; y++)
                    maps.SetTile(map.Grid, new Vector2i(x, y), map.Tile.Tile);

                if (pirateBase)
                    SEntMan.AddComponent<PirateBaseComponent>(map.Grid);

                var station = SEntMan.SpawnEntity(null, map.MapCoords);
                SEntMan.AddComponent<StationDataComponent>(station);
                SEntMan.AddComponent<StationEventEligibleComponent>(station);
                SEntMan.System<StationSystem>().AddGridToStation(station, map.Grid);
                SEntMan.SpawnEntity(Vent, map.GridCoords);
            });
            await Pair.RunTicksSync(60);
            await Server.WaitPost(() => SEntMan.System<GameTicker>().StartGameRule(prototype, out rule));
            await Server.WaitAssertion(() =>
            {
                var count = 0;
                var query = SEntMan.EntityQueryEnumerator<MetaDataComponent>();
                while (query.MoveNext(out _, out var metadata))
                {
                    if (metadata.EntityPrototype?.ID == Marker)
                        count++;
                }

                Assert.That(count, Is.EqualTo(expectedCount));
            });
        }
        finally
        {
            await Server.WaitPost(() =>
            {
                if (SEntMan.EntityExists(rule))
                {
                    SEntMan.System<GameTicker>().EndGameRule(rule);
                    SEntMan.DeleteEntity(rule);
                }

                SEntMan.DeleteEntity(map.MapUid);
            });
        }
    }
}
