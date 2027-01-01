using System.Threading.Tasks;
using Content.IntegrationTests.Fixtures;
using Content.Shared.Interaction;
using Content.Shared.Silicons.StationAi;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._Sunrise.Silicons;

/// <summary>
/// Движок проверяет дальность до открытых интерфейсов в нескольких потоках, и зрение ИИ не должно от этого ломаться.
/// </summary>
[TestOf(typeof(StationAiVisionSystem))]
public sealed class StationAiVisionThreadTest : GameTest
{
    private const string Ai = "SunriseVisionTestAi";
    private const string Camera = "SunriseVisionTestCamera";

    [TestPrototypes]
    private const string Prototypes = $@"
- type: entity
  id: {Ai}
  components:
  - type: StationAiOverlay

- type: entity
  id: {Camera}
  components:
  - type: StationAiVision
";

    [Test]
    public async Task RangeChecksFromSeveralThreads()
    {
        var map = await Pair.CreateTestMap();

        await Server.WaitAssertion(() =>
        {
            var maps = Server.System<SharedMapSystem>();
            for (var x = 0; x < 40; x++)
            {
                maps.SetTile(map.Grid.Owner, map.Grid.Comp, new Vector2i(x, 0), map.Tile.Tile);
            }

            var ai = SEntMan.SpawnEntity(Ai, map.GridCoords);
            for (var x = 0; x < 4; x++)
            {
                SEntMan.SpawnEntity(Camera, map.GridCoords.Offset(new Vector2i(x, 0)));
            }

            // Первая цель рядом с камерами, вторая далеко за пределами их обзора.
            var near = SEntMan.SpawnEntity(null, map.GridCoords.Offset(new Vector2i(5, 0)));
            var far = SEntMan.SpawnEntity(null, map.GridCoords.Offset(new Vector2i(35, 0)));
            var results = new bool[400];

            Parallel.For(0, results.Length, i =>
            {
                var ev = new InRangeOverrideEvent(ai, i % 2 == 0 ? near : far);
                SEntMan.EventBus.RaiseLocalEvent(ai, ref ev);
                results[i] = ev.InRange;
            });

            for (var i = 0; i < results.Length; i++)
            {
                Assert.That(results[i], Is.EqualTo(i % 2 == 0), $"Проверка {i}");
            }
        });
    }
}
