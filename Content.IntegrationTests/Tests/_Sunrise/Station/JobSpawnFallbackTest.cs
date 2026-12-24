#nullable enable
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server._Sunrise.Station;
using Content.Server.Spawners.Components;
using Content.Server.Station.Systems;
using Content.Shared.Preferences;
using Content.Shared.Roles;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Sunrise.Station;

/// <summary>
/// Где появляется роль, для которой на карте станции нет своей точки.
/// </summary>
[TestOf(typeof(JobSpawnFallbackSystem))]
public sealed class JobSpawnFallbackTest : StationFixture
{
    private const string Station = "SunriseJobSpawnFallbackTestStation";

    private const string AnyJobPoint = "SpawnPointAnyJob";
    private const string CourierPoint = "SpawnPointMailCarrier";
    private const string LateJoinPoint = "SpawnPointLatejoin";
    private const string LibrarianPoint = "SpawnPointLibrarian";
    private const string QuartermasterPoint = "SpawnPointQuartermaster";
    private const string TechnicianPoint = "SpawnPointCargoTechnician";

    private static readonly ProtoId<JobPrototype> Courier = "MailCarrier";

    [TestPrototypes]
    private static readonly string Prototypes = $@"
- type: entity
  id: {Station}
  parent: [ BaseStation, BaseStationJobsSpawning ]
  components:
  - type: JobSpawnFallback
    jobs:
      {Courier}: [ Librarian, CargoTechnician, Quartermaster ]
";

    [SidedDependency(Side.Server)] private readonly StationSpawningSystem _stationSpawning = default!;

    [TestCase(SpawnPointType.Job)]
    [TestCase(SpawnPointType.LateJoin)]
    [RunOnSide(Side.Server)]
    [Description("The first listed role that has a point on this very station lends it.")]
    public void SimilarRoleLendsItsPoint(SpawnPointType type)
    {
        var otherHull = CreateHull();
        Place(otherHull, LibrarianPoint, (1, 1));
        CreateStation(Station, otherHull);

        var hull = CreateHull();
        Place(hull, QuartermasterPoint, (0, 0));
        var expected = Place(hull, TechnicianPoint, (2, 2));
        var station = CreateStation(Station, hull);

        AssertCourierAppears(station, type, expected);
    }

    [TestCase(CourierPoint)]
    [TestCase(AnyJobPoint)]
    [RunOnSide(Side.Server)]
    [Description("A point that suits the role as it is comes before any borrowed one.")]
    public void FittingPointComesFirst(string fitting)
    {
        var hull = CreateHull();
        Place(hull, TechnicianPoint, (0, 0));
        var expected = Place(hull, fitting, (2, 2));
        var station = CreateStation(Station, hull);

        AssertCourierAppears(station, SpawnPointType.Job, expected);
    }

    [TestCase(SpawnPointType.LateJoin, LateJoinPoint)]
    [TestCase(SpawnPointType.Job, TechnicianPoint)]
    [RunOnSide(Side.Server)]
    [Description("Late joiners keep the late join point, and only they use it.")]
    public void LateJoinPointServesLatecomers(SpawnPointType type, string expected)
    {
        var hull = CreateHull();
        var late = Place(hull, LateJoinPoint, (0, 0));
        var technician = Place(hull, TechnicianPoint, (2, 2));
        var station = CreateStation(Station, hull);

        AssertCourierAppears(station, type, expected == LateJoinPoint ? late : technician);
    }

    private void AssertCourierAppears(EntityUid station, SpawnPointType type, EntityUid expected)
    {
        var courier = _stationSpawning.SpawnPlayerCharacterOnStation(station,
            Courier,
            new HumanoidCharacterProfile(),
            spawnPointType: type);

        Assert.That(courier, Is.Not.Null);
        Assert.That(SComp<TransformComponent>(courier!.Value).Coordinates,
            Is.EqualTo(SComp<TransformComponent>(expected).Coordinates));
    }
}
