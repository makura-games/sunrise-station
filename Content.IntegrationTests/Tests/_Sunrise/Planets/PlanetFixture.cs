#nullable enable
using Content.IntegrationTests.Fixtures.Attributes;
using Content.IntegrationTests.Tests._Sunrise.Station;
using Content.Server._Sunrise.Planets;
using Content.Server._Sunrise.Planets.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._Sunrise.Planets;

/// <summary>
/// Общее для тестов планет: станция, карта которой стала планетой.
/// </summary>
public abstract class PlanetFixture : StationFixture
{
    /// <summary>
    /// Клетки, на которых стоит корпус, созданный без указания места.
    /// </summary>
    protected static readonly Box2i Hull = new(10, 10, 15, 15);

    [SidedDependency(Side.Server)] private readonly PlanetSystem _planet = default!;

    /// <summary>
    /// Собирает станцию из корпусов и возвращает планету, которой стала их карта.
    /// </summary>
    protected Entity<PlanetComponent> CreatePlanet(string station, params EntityUid[] hulls)
    {
        var uid = CreateStation(station, hulls);
        Assert.That(_planet.TryGetStationPlanet(uid, out var planet), Is.True, $"{station} does not stand on a planet");
        return planet;
    }

    /// <summary>
    /// Планета на новой карте, где станция - один корпус на клетках <see cref="Hull"/>.
    /// </summary>
    protected Entity<PlanetComponent> CreatePlanet(string station)
    {
        return CreatePlanet(station, CreateHull(CreateLobbyMap(), Hull.BottomLeft));
    }
}
