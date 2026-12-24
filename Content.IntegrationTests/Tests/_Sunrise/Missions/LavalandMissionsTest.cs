#nullable enable
using System.Linq;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server._Sunrise.Missions;
using Content.Server._Sunrise.Missions.Components;
using Content.Server._Sunrise.Planets;
using Content.Server._Sunrise.StasisPods;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._Sunrise.Missions;

/// <summary>
/// Прототипы миссий Лаваленда: их точки интереса и правда ставят цели, причём не меньше, чем нужно для успеха.
/// </summary>
[TestOf(typeof(StationMissionPrototype))]
public sealed class LavalandMissionsTest : MissionFixture
{
    private const string RescueStation = "SunriseLavalandMissionsTestRescueStation";
    private const string Rescue = "SunriseLavalandMissionsTestRescue";

    [TestPrototypes]
    private static readonly string Prototypes = $@"
- type: stationMission
  id: {Rescue}
  {Texts}
  targets:
  - poi: SunrisePoiExpeditionWreck
    marker: {Text}

- type: entity
  id: {RescueStation}
  parent: {PlainStation}
  components:
  - type: StationMissions
    missions: [ {Rescue} ]
";

    [SidedDependency(Side.Server)] private readonly PlanetPoiSystem _poi = default!;

    [TestCase("SunriseMissionStormSensors", 4)]
    [TestCase("SunriseMissionGreatVein", 1)]
    [TestCase("SunriseMissionLostExpedition", 3)]
    [TestCase("SunriseMissionNestingGround", 3)]
    [TestCase("SunriseMissionGuardian", 2)]
    [RunOnSide(Side.Server)]
    public void SitesHoldEveryTarget(string id, int expected)
    {
        CreateStation(PlainStation, out var planet);
        var mission = SProtoMan.Index<StationMissionPrototype>(id);

        foreach (var entry in mission.Targets)
        {
            for (var i = 0; i < entry.Count; i++)
            {
                Assert.That(_poi.TrySpawnPoi(planet, entry.Poi, out _), Is.True, $"No place for {entry.Poi}");
            }
        }

        var targets = Count<MissionTargetActivatedComponent>(planet)
                      + Count<MissionTargetDeliveredComponent>(planet)
                      + Count<MissionTargetDestroyedComponent>(planet)
                      + Count<MissionTargetVentTappedComponent>(planet);

        Assert.That(targets, Is.EqualTo(expected));
        Assert.That(mission.RequiredTargets ?? targets, Is.InRange(1, targets));
    }

    [Test]
    public async Task ExpeditionIsFoundInsideItsPods()
    {
        var mission = await StartMission(RescueStation, Rescue);

        await Server.WaitAssertion(() =>
        {
            var pods = mission.Targets.Count(uid => SEntMan.HasComponent<InStasisPodComponent>(uid));
            var markers = mission.Targets.Count(uid => IsMarked(mission.Station, uid));

            using (Assert.EnterMultipleScope())
            {
                Assert.That(mission.Targets, Has.Count.EqualTo(3));
                Assert.That(pods, Is.EqualTo(3), "Someone lies outside a pod and will not live to see the rescuers");
                Assert.That(markers, Is.EqualTo(1), "One wreck needs one label on the map");
            }
        });
    }

    private int Count<T>(EntityUid planet) where T : IComponent
    {
        var count = 0;
        var targets = SEntMan.EntityQueryEnumerator<T, TransformComponent>();
        while (targets.MoveNext(out _, out _, out var xform))
        {
            if (xform.MapUid == planet)
                count++;
        }

        return count;
    }
}
