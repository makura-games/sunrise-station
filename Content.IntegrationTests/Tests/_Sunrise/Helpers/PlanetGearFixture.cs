#nullable enable
using System.Collections.Generic;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.IntegrationTests.Tests._Sunrise.Planets;
using Content.Server._Sunrise.Planets.Components;
using Content.Shared.Hands.EntitySystems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._Sunrise.Helpers;

/// <summary>
/// Общее для тестов снаряжения, которому нужна планета: ровная земля, где нечем дышать, корпус станции
/// и человек с вещью в руке. Методы вызываются в потоке сервера.
/// </summary>
public abstract class PlanetGearFixture : PlanetFixture
{
    /// <summary>
    /// Станция на планете, где нет ни скал, ни точек интереса.
    /// </summary>
    protected const string PlainStation = "SunrisePlanetGearTestStation";

    /// <summary>
    /// Голая земля из тайлов <see cref="NaturalFloor"/>.
    /// </summary>
    protected const string PlainBiome = "SunrisePlanetGearTestPlain";

    protected const string NaturalFloor = "FloorBasalt";
    protected const string Human = "MobHuman";

    [TestPrototypes]
    private const string PlainPrototypes = $@"
- type: biomeTemplate
  id: {PlainBiome}
  layers:
  - !type:BiomeTileLayer
    threshold: -1
    tile: {NaturalFloor}

- type: planetProfile
  id: SunrisePlanetGearTestPlanet
  name: sunrise-planets-lavaland-name
  range: 100
  preloadRange: 8
  zones:
  - id: Plain
    biome: {PlainBiome}
  atmosphere:
    volume: 2500
    temperature: 293.15
    moles:
      CarbonDioxide: 40

- type: entity
  id: {PlainStation}
  parent: BaseStation
  components:
  - type: StationPlanet
    profile: SunrisePlanetGearTestPlanet
";

    [SidedDependency(Side.Server)] private readonly SharedHandsSystem _hands = default!;
    [SidedDependency(Side.Server)] private readonly SharedMapSystem _map = default!;

    /// <summary>
    /// Планета, на которой уже идёт время.
    /// </summary>
    /// <param name="station">Прототип станции.</param>
    /// <param name="hull">Корпус станции на клетках <see cref="PlanetFixture.Hull"/>.</param>
    protected Entity<PlanetComponent> StartPlanet(string station, out EntityUid hull)
    {
        hull = CreateHull(CreateLobbyMap(), Hull.BottomLeft);
        var planet = CreatePlanet(station, hull);
        _map.InitializeMap(planet.Owner);
        return planet;
    }

    /// <summary>
    /// Середина тайла корпуса или самой планеты.
    /// </summary>
    protected static EntityCoordinates OnTile(EntityUid grid, Vector2i tile)
    {
        return new EntityCoordinates(grid, tile + Vector2Helpers.Half);
    }

    /// <summary>
    /// Человек, который держит в руке только что созданную вещь.
    /// </summary>
    protected EntityUid SpawnHolder(EntityCoordinates coordinates, string item, out EntityUid held)
    {
        var holder = SSpawnAtPosition(Human, coordinates);
        held = SSpawnAtPosition(item, coordinates);
        Assert.That(_hands.TryPickupAnyHand(holder, held), Is.True);
        return holder;
    }

    /// <summary>
    /// Все сущности прототипа на карте планеты.
    /// </summary>
    protected List<EntityUid> Find(EntityUid planet, string prototype)
    {
        var found = new List<EntityUid>();

        var query = SEntMan.AllEntityQueryEnumerator<MetaDataComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var meta, out var xform))
        {
            if (xform.MapUid == planet && meta.EntityPrototype?.ID == prototype)
                found.Add(uid);
        }

        return found;
    }
}
