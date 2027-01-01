using System.IO;
using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.Server.Temperature.Components;
using Content.Server.Temperature.Systems;
using Content.Shared.Temperature.Components;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._Sunrise.Temperature;

/// <summary>
/// Мясо на старой карте сохранено после MapInit и без теплоёмкости. После загрузки его температура не должна становиться NaN.
/// </summary>
[TestOf(typeof(TemperatureSystem))]
public sealed class SavedInternalTemperatureTest : GameTest
{
    private const string Meat = "SunriseTemperatureTestSavedMeat";

    [TestPrototypes]
    private const string Prototypes = $@"
- type: entity
  id: {Meat}
  components:
  - type: Physics
    bodyType: Dynamic
  - type: Temperature
  - type: InternalTemperature
";

    private const string MapData = $@"
meta:
  format: 7
  category: Map
  engineVersion: 275.0.0
  forkId: """"
  forkVersion: """"
  time: 08/22/2026 08:21:51
  entityCount: 2
maps:
- 1
grids: []
orphans: []
nullspace: []
tilemap: {{}}
entities:
- proto: """"
  entities:
  - uid: 1
    components:
    - type: MetaData
      name: Map Entity
    - type: Transform
    - type: Map
      mapPaused: True
- proto: {Meat}
  entities:
  - uid: 2
    mapInit: true
    paused: true
    components:
    - type: Transform
      parent: 1
    - type: InternalTemperature
      temperature: 2.799935
";

    [Test]
    public async Task SavedInternalTemperatureStaysValid()
    {
        var loader = SEntMan.System<MapLoaderSystem>();
        var mapSystem = SEntMan.System<SharedMapSystem>();
        EntityUid mapUid = default;
        EntityUid meat = default;

        await Server.WaitPost(() =>
        {
            Assert.That(loader.TryLoadGeneric(new StringReader(MapData), "test", out var maps, out _));
            mapUid = maps!.Single().Owner;

            var children = SEntMan.GetComponent<TransformComponent>(mapUid).ChildEnumerator;
            Assert.That(children.MoveNext(out meat));

            mapSystem.InitializeMap(mapUid);
        });

        await Pair.RunTicksSync(5);

        await Server.WaitAssertion(() =>
        {
            var inner = SEntMan.GetComponent<InternalTemperatureComponent>(meat);
            var surface = SEntMan.GetComponent<TemperatureComponent>(meat);

            Assert.That(inner.HeatCapacity, Is.GreaterThan(0f));
            Assert.That(inner.Temperature, Is.GreaterThan(2.8f).And.LessThan(surface.Temperature));
            Assert.That(float.IsFinite(surface.Temperature));
        });

        await Server.WaitPost(() => SEntMan.DeleteEntity(mapUid));
    }
}
