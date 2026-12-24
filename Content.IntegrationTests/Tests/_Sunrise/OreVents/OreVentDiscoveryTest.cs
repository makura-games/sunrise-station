#nullable enable
using System.Linq;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.IntegrationTests.Tests._Sunrise.Planets;
using Content.Server._Sunrise.MapMarkers;
using Content.Server._Sunrise.OreVents;
using Content.Server._Sunrise.Planets;
using Content.Server._Sunrise.Planets.Components;
using Content.Shared._Sunrise.OreVents;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._Sunrise.OreVents;

/// <summary>
/// Какую из жил новой планеты станция знает с самого начала.
/// </summary>
[TestOf(typeof(OreVentSystem))]
public sealed class OreVentDiscoveryTest : PlanetFixture
{
    private const string Station = "SunriseOreVentDiscoveryTestStation";

    // Большим площадкам место ищут первыми, поэтому средняя жила всегда помещается у самой станции.
    [TestPrototypes]
    private const string Prototypes = $@"
- type: biomeTemplate
  id: SunriseOreVentDiscoveryTestDesert
  layers:
  - !type:BiomeTileLayer
    threshold: -1
    tile: FloorAsteroidSand

- type: planetPoi
  id: SunriseOreVentDiscoveryTestMedium
  source: !type:EntityPoiSource
    prototype: SunriseOreVentMedium
  radius: 9
  minDistance: 10
  maxDistance: 20

- type: planetProfile
  id: SunriseOreVentDiscoveryTest
  name: sunrise-planets-lavaland-name
  range: 100
  preloadRange: 8
  zones:
  - id: Desert
    biome: SunriseOreVentDiscoveryTestDesert
  atmosphere:
    volume: 2500
  pois:
  - poi: SunriseOreVentDiscoveryTestMedium
  - poi: SunrisePoiOreVentSmall
    count: {{ min: 3, max: 3 }}

- type: entity
  id: {Station}
  parent: BaseStation
  components:
  - type: StationPlanet
    profile: SunriseOreVentDiscoveryTest
    seed: 1
";

    [SidedDependency(Side.Server)] private readonly PlanetSystem _planet = default!;
    [SidedDependency(Side.Server)] private readonly SharedTransformSystem _transform = default!;

    [Test]
    public async Task StationKnowsTheNearestVentWithDrone()
    {
        Entity<PlanetComponent> planet = default;

        await Server.WaitPost(() => planet = CreatePlanet(Station));
        await Server.WaitRunTicks(10);

        await Server.WaitAssertion(() =>
        {
            var vents = planet.Comp!.Pois
                .Select(poi => SEntity<OreVentComponent>(poi.Entities.Single()))
                .OrderBy(vent => _planet.GetStationDistance(planet, _transform.GetWorldPosition(vent)))
                .ToList();

            Assert.That(vents, Has.Count.EqualTo(4));
            Assert.That(vents[0].Comp.Drone, Is.Null, "The nearest vent needs a rig");

            var states = vents.Select(vent => vent.Comp.State);
            Assert.That(states, Is.EqualTo(new[]
            {
                OreVentState.Hidden, OreVentState.Discovered, OreVentState.Hidden, OreVentState.Hidden,
            }));

            var marked = vents.Select(vent => SEntMan.HasComponent<MapMarkerComponent>(vent));
            Assert.That(marked, Is.EqualTo(new[] { false, true, false, false }));
        });
    }
}
