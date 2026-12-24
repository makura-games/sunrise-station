#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server._Sunrise.Encounters;
using Content.Server._Sunrise.Missions.Components;
using Content.Server._Sunrise.Missions.Targets;
using Content.Server._Sunrise.OreVents;
using Content.Shared._Sunrise.Missions;
using Content.Shared.DoAfter;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._Sunrise.Missions;

/// <summary>
/// Что нужно сделать с целью миссии, чтобы её засчитали, и чего для этого мало.
/// </summary>
public sealed class MissionTargetTest : MissionFixture
{
    private const string HuntStation = "SunriseMissionTargetTestHuntStation";
    private const string RescueStation = "SunriseMissionTargetTestRescueStation";
    private const string TuningStation = "SunriseMissionTargetTestTuningStation";
    private const string VentStation = "SunriseMissionTargetTestVentStation";

    private const string Hunt = "SunriseMissionTargetTestHunt";
    private const string Rescue = "SunriseMissionTargetTestRescue";
    private const string Tuning = "SunriseMissionTargetTestTuning";
    private const string Vent = "SunriseMissionTargetTestVent";

    private const string Human = "MobHuman";
    private const string Wrench = "Wrench";
    private const string Multitool = "Multitool";

    private const int Tickets = 50;

    [TestPrototypes]
    private static readonly string Prototypes = $@"
- type: entity
  id: SunriseMissionTargetTestMonster
  parent: {Mob}
  components:
  - type: MissionTargetDestroyed

- type: planetPoi
  id: SunriseMissionTargetTestMonster
  source: !type:EntityPoiSource
    prototype: SunriseMissionTargetTestMonster

- type: stationMission
  id: {Hunt}
  {Texts}
  targets:
  - poi: SunriseMissionTargetTestMonster
    count: 3
    marker: {Text}
  participantTickets: {Tickets}

- type: entity
  id: {HuntStation}
  parent: {PlainStation}
  components:
  - type: StationMissions
    missions: [ {Hunt} ]

- type: entity
  id: SunriseMissionTargetTestPatient
  parent: {Mob}
  components:
  - type: MissionTargetDelivered

- type: planetPoi
  id: SunriseMissionTargetTestPatient
  source: !type:EntityPoiSource
    prototype: SunriseMissionTargetTestPatient

- type: stationMission
  id: {Rescue}
  {Texts}
  targets:
  - poi: SunriseMissionTargetTestPatient
    count: 2
    marker: {Text}
  requiredTargets: 1

- type: entity
  id: {RescueStation}
  parent: {PlainStation}
  components:
  - type: StationMissions
    missions: [ {Rescue} ]

- type: stationMission
  id: {Tuning}
  {Texts}
  targets:
  - poi: SunrisePoiStormSensorNear
    marker: {Text}

- type: entity
  id: {TuningStation}
  parent: {PlainStation}
  components:
  - type: StationMissions
    missions: [ {Tuning} ]

- type: entity
  id: {Vent}
  components:
  - type: MissionTargetVentTapped

- type: planetPoi
  id: {Vent}
  source: !type:EntityPoiSource
    prototype: {Vent}

- type: stationMission
  id: {Vent}
  {Texts}
  targets:
  - poi: {Vent}
    marker: {Text}
  participantTickets: {Tickets}

- type: entity
  id: {VentStation}
  parent: {PlainStation}
  components:
  - type: StationMissions
    missions: [ {Vent} ]
";

    [SidedDependency(Side.Server)] private readonly MobStateSystem _mobState = default!;
    [SidedDependency(Side.Server)] private readonly SharedAppearanceSystem _appearance = default!;
    [SidedDependency(Side.Server)] private readonly SharedHandsSystem _hands = default!;
    [SidedDependency(Side.Server)] private readonly SharedInteractionSystem _interaction = default!;
    [SidedDependency(Side.Server)] private readonly SharedTransformSystem _transform = default!;

    [Test]
    [TestOf(typeof(MissionTargetDestroyedSystem))]
    public async Task EveryWayToDestroyATargetCounts()
    {
        var mission = await StartMission(HuntStation, Hunt);
        EntityUid hunter = default;

        await Server.WaitAssertion(() =>
        {
            hunter = SpawnCrew(new EntityCoordinates(mission.Planet, 0, 0));

            SDeleteNow(mission.Targets[0]);
            Assert.That(CountCompleted(mission), Is.EqualTo(1), "A deleted target");

            _mobState.ChangeMobState(mission.Targets[1], MobState.Dead);
            Assert.That(CountCompleted(mission), Is.EqualTo(2), "A killed target");

            var ev = new BossDefeatedEvent(mission.Targets[2], new List<EntityUid> { hunter });
            SEntMan.EventBus.RaiseLocalEvent(mission.Targets[2], ref ev, true);
            Assert.That(CountCompleted(mission), Is.EqualTo(3), "A defeated boss");
        });
        await WaitForEnd(mission.Station, success: true);

        await Server.WaitAssertion(() =>
            Assert.That(CountTickets(hunter), Is.EqualTo(Tickets), "The one who defeated the boss was not paid"));
    }

    [Test]
    [TestOf(typeof(MissionTargetDeliveredSystem))]
    public async Task OnlyTheLivingAreDelivered()
    {
        var mission = await StartMission(RescueStation, Rescue);
        await RunSeconds(2);

        await Server.WaitAssertion(() =>
        {
            Assert.That(CountCompleted(mission), Is.Zero, "The ground around the station is not the station");

            _mobState.ChangeMobState(mission.Targets[0], MobState.Dead);
            _transform.SetCoordinates(mission.Targets[0], OnHull(mission.Station, 1, 1));
        });
        await RunSeconds(2);

        await Server.WaitAssertion(() =>
        {
            Assert.That(CountCompleted(mission), Is.Zero, "A dead body was accepted");

            _transform.SetCoordinates(mission.Targets[1], OnHull(mission.Station, 3, 3));
        });
        await WaitForEnd(mission.Station, success: true);
    }

    [Test]
    [TestOf(typeof(MissionTargetActivatedSystem))]
    public async Task SensorIsTunedOnlyByAFinishedWork()
    {
        var mission = await StartMission(TuningStation, Tuning);
        var sensor = mission.Targets.Single();
        EntityUid engineer = default;
        EntityUid multitool = default;
        EntityCoordinates place = default;

        await Server.WaitAssertion(() =>
        {
            place = SComp<TransformComponent>(sensor).Coordinates.Offset(Vector2.UnitX);
            engineer = SpawnCrew(place, Human);

            var wrench = SSpawnAtPosition(Wrench, place);
            Assert.That(_hands.TryPickupAnyHand(engineer, wrench), Is.True);
            _interaction.InteractUsing(engineer, wrench, sensor, place);
            Assert.That(
                SEntMan.HasComponent<ActiveDoAfterComponent>(engineer),
                Is.False,
                "A wrench cannot tune the sensor");
            Assert.That(_hands.TryDrop(engineer, wrench), Is.True);

            multitool = SSpawnAtPosition(Multitool, place);
            Assert.That(_hands.TryPickupAnyHand(engineer, multitool), Is.True);
            _interaction.InteractUsing(engineer, multitool, sensor, place);
            Assert.That(GetState(sensor), Is.EqualTo(MissionTargetState.Working));

            // Мастера отвлекли на полпути.
            _transform.SetCoordinates(engineer, place.Offset(new Vector2(5, 0)));
        });
        await RunSeconds(1);

        await Server.WaitAssertion(() =>
        {
            Assert.That(GetState(sensor), Is.EqualTo(MissionTargetState.Idle), "The work was not interrupted");
            Assert.That(CountCompleted(mission), Is.Zero);

            _transform.SetCoordinates(engineer, place);
            _interaction.InteractUsing(engineer, multitool, sensor, place);
        });
        await WaitForEnd(mission.Station, success: true);

        await Server.WaitAssertion(() => Assert.That(GetState(sensor), Is.EqualTo(MissionTargetState.Done)));
    }

    [Test]
    [TestOf(typeof(MissionTargetVentTappedSystem))]
    public async Task TappedVentCountsTogetherWithItsDefenders()
    {
        var mission = await StartMission(VentStation, Vent);
        EntityUid defender = default;

        await Server.WaitPost(() =>
        {
            defender = SpawnCrew(new EntityCoordinates(mission.Planet, 0, 0));

            var ev = new OreVentTappedEvent(mission.Targets[0], new List<EntityUid> { defender });
            SEntMan.EventBus.RaiseLocalEvent(mission.Targets[0], ref ev, true);
        });
        await WaitForEnd(mission.Station, success: true);

        await Server.WaitAssertion(() =>
            Assert.That(CountTickets(defender), Is.EqualTo(Tickets), "The defender was not paid"));
    }

    private int CountCompleted(StartedMission mission)
    {
        return SComp<ActiveStationMissionComponent>(mission.Station).Completed;
    }

    private MissionTargetState GetState(EntityUid target)
    {
        return _appearance.TryGetData<MissionTargetState>(target, MissionTargetVisuals.State, out var state)
            ? state
            : MissionTargetState.Idle;
    }
}
