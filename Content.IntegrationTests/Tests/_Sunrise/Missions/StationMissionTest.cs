#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server._Sunrise.MapMarkers;
using Content.Server._Sunrise.Missions;
using Content.Server._Sunrise.Missions.Components;
using Content.Server._Sunrise.Planets;
using Content.Server._Sunrise.Planets.Components;
using Content.Server._Sunrise.Weather;
using Content.Server.Cargo.Systems;
using Content.Server.RoundEnd;
using Content.Shared._Sunrise.Missions;
using Content.Shared.CCVar;
using Content.Shared.Mind;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Robust.Server.GameObjects;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._Sunrise.Missions;

/// <summary>
/// Путь миссии от предложения на доске до расчёта с участниками.
/// </summary>
[TestOf(typeof(StationMissionSystem))]
public sealed class StationMissionTest : MissionFixture
{
    private const string BoardStation = "SunriseStationMissionTestBoardStation";
    private const string RotatingStation = "SunriseStationMissionTestRotatingStation";
    private const string LockedStation = "SunriseStationMissionTestLockedStation";
    private const string StormStation = "SunriseStationMissionTestStormStation";
    private const string AutoCallStation = "SunriseStationMissionTestAutoCallStation";
    private const string TrioStation = "SunriseStationMissionTestTrioStation";
    private const string TimedStation = "SunriseStationMissionTestTimedStation";
    private const string DeliveryStation = "SunriseStationMissionTestDeliveryStation";
    private const string SimpleStation = "SunriseStationMissionTestSimpleStation";
    private const string NeighboursStation = "SunriseStationMissionTestNeighboursStation";

    private const string Trio = "SunriseStationMissionTestTrio";
    private const string Timed = "SunriseStationMissionTestTimed";
    private const string Delivery = "SunriseStationMissionTestDelivery";
    private const string Simple = "SunriseStationMissionTestSimple";
    private const string Neighbours = "SunriseStationMissionTestNeighbours";
    private const string NeedsPlayer = "SunriseStationMissionTestNeedsPlayer";
    private const string NeedsTime = "SunriseStationMissionTestNeedsTime";

    private const string Account = "Cargo";
    private const int Tickets = 50;
    private const float ClusterRadius = 25f;
    private const float ParticipantRange = 70f;

    [TestPrototypes]
    private static readonly string Prototypes = $@"
- type: stationMission
  id: {Trio}
  {Texts}
  maxCompletions: 1
  targets:
  - poi: {Poi}
    marker: {Text}
  - poi: {Poi}
    count: 2
    clusterRadius: {ClusterRadius}
    marker: {Text}
  requiredTargets: 2
  rewards:
  - !type:MoneyReward
    amount: 1000
    account: {Account}
  participantTickets: {Tickets}

- type: stationMission
  id: {Timed}
  {Texts}
  maxCompletions: 1
  timeLimit: 4
  targets:
  - poi: {Poi}
    count: 2
    marker: {Text}
    temporary: true
  - poi: {Poi}
    marker: {Text}
  rewards:
  - !type:MoneyReward
    amount: 1000
    account: {Account}

- type: stationMission
  id: {Delivery}
  {Texts}
  targets:
  - poi: SunriseStationMissionTestPackage
    count: 2
    marker: {Text}

- type: stationMission
  id: {Simple}
  {Texts}
  targets:
  - poi: {Poi}
    marker: {Text}
  participantTickets: {Tickets}
  participantRange: {ParticipantRange}

- type: stationMission
  id: {Neighbours}
  {Texts}
  targets:
  - poi: SunriseStationMissionTestNeighbours
    marker: {Text}

- type: stationMission
  id: {NeedsPlayer}
  {Texts}
  minPlayers: 1
  targets:
  - poi: {Poi}
    marker: {Text}

- type: stationMission
  id: {NeedsTime}
  {Texts}
  earliestRoundTime: 1h
  targets:
  - poi: {Poi}
    marker: {Text}

- type: planetPoi
  id: SunriseStationMissionTestPackage
  source: !type:EntityPoiSource
    prototype: SunriseStationMissionTestPackage
  radius: 1

- type: entity
  id: SunriseStationMissionTestPackage
  components:
  - type: MissionTargetDelivered

- type: planetPoi
  id: SunriseStationMissionTestNeighbours
  source: !type:LayoutPoiSource
    layout: SunriseStationMissionTestNeighbours
  radius: 2

- type: tileLayout
  id: SunriseStationMissionTestNeighbours
  rows:
  - ""T T""
  legend:
    T:
      entities:
      - {Target}

- type: entity
  id: {BoardStation}
  parent: {PlainStation}
  components:
  - type: StationMissions
    missions: [ {Trio}, {Timed}, {Simple} ]
    offerCount: 2
    offerInterval: 0

- type: entity
  id: {RotatingStation}
  parent: {PlainStation}
  components:
  - type: StationMissions
    missions: [ {Trio}, {Simple} ]
    offerCount: 1
    offerInterval: 0
    offerLifetime: 1

- type: entity
  id: {LockedStation}
  parent: {PlainStation}
  components:
  - type: StationMissions
    missions: [ {NeedsPlayer}, {NeedsTime} ]
    offerInterval: 0

- type: entity
  parent: WeatherAshfallHeavy
  id: SunriseStationMissionTestStorm
  components:
  - type: WeatherHazard
    effects: []

- type: planetProfile
  id: SunriseStationMissionTestStormPlanet
  name: sunrise-planets-lavaland-name
  preloadRange: 8
  zones:
  - id: Plain
    biome: SunriseMissionTestPlain
  atmosphere:
    volume: 2500
  components:
  - type: WeatherSchedule
    firstDelay: {{ min: 45, max: 45 }}
    entries:
    - warning:
        weather: WeatherAshfallLight
        duration: 5
      active:
        weather: SunriseStationMissionTestStorm
        duration: {{ min: 20, max: 20 }}

- type: entity
  id: {StormStation}
  parent: {PlainStation}
  components:
  - type: StationPlanet
    profile: SunriseStationMissionTestStormPlanet
  - type: StationMissions
    missions: [ {Simple} ]
    stormMargin: 1m

- type: entity
  id: {AutoCallStation}
  parent: {PlainStation}
  components:
  - type: StationMissions
    missions: [ {Simple} ]
    evacuationMargin: 200000m

- type: entity
  id: {TrioStation}
  parent: {PlainStation}
  components:
  - type: StationBankAccount
    increasePerSecond: 0
  - type: StationMissions
    missions: [ {Trio}, {Simple} ]
    offerInterval: 0
    cooldown: 4

- type: entity
  id: {TimedStation}
  parent: {PlainStation}
  components:
  - type: StationBankAccount
    increasePerSecond: 0
  - type: StationMissions
    missions: [ {Timed} ]
    cooldown: 0

- type: entity
  id: {DeliveryStation}
  parent: {PlainStation}
  components:
  - type: StationMissions
    missions: [ {Delivery} ]

- type: entity
  id: {SimpleStation}
  parent: {PlainStation}
  components:
  - type: StationMissions
    missions: [ {Simple} ]

- type: entity
  id: {NeighboursStation}
  parent: {PlainStation}
  components:
  - type: StationMissions
    missions: [ {Neighbours} ]
";

    [SidedDependency(Side.Server)] private readonly CargoSystem _cargo = default!;
    [SidedDependency(Side.Server)] private readonly MobStateSystem _mobState = default!;
    [SidedDependency(Side.Server)] private readonly PlanetSystem _planet = default!;
    [SidedDependency(Side.Server)] private readonly RoundEndSystem _roundEnd = default!;
    [SidedDependency(Side.Server)] private readonly SharedMindSystem _mind = default!;
    [SidedDependency(Side.Server)] private readonly SharedTransformSystem _transform = default!;
    [SidedDependency(Side.Server)] private readonly StationMissionSystem _missions = default!;
    [SidedDependency(Side.Server)] private readonly UserInterfaceSystem _ui = default!;
    [SidedDependency(Side.Server)] private readonly WeatherScheduleSystem _weather = default!;

    [Test]
    public async Task BoardShowsDifferentMissionsWithinReach()
    {
        var (station, planet) = await CreateBoard(BoardStation);
        await PoolManager.WaitUntil(Server, () => station.Comp.Offers.Count >= 2);
        await RunSeconds(3);

        await Server.WaitAssertion(() =>
        {
            var offers = station.Comp.Offers;
            Assert.That(offers, Has.Count.EqualTo(2), "The board has room for two offers");
            Assert.That(offers[0].Mission, Is.Not.EqualTo(offers[1].Mission));

            using (Assert.EnterMultipleScope())
            {
                foreach (var offer in offers)
                {
                    foreach (var site in offer.Sites)
                    {
                        AssertWithinReach(planet, site.Tile);
                        Assert.That(site.Info.Distance, Is.EqualTo((int) MathF.Round(GetDistance(planet, site.Tile))));
                    }

                    if (offer.Mission.Id == Trio)
                        AssertCluster(offer.Sites);
                }
            }
        });
    }

    [Test]
    public async Task OffersDoNotChangeWhileSomeoneReadsThem()
    {
        var (station, _) = await CreateBoard(RotatingStation);
        await PoolManager.WaitUntil(Server, () => station.Comp.Offers.Count == 1);

        EntityUid board = default;
        EntityUid reader = default;
        StationMissionOffer? shown = null;
        await Server.WaitAssertion(() =>
        {
            board = SSpawnAtPosition(Board, OnHull(station, 2, 2));
            reader = SSpawnAtPosition(Mob, OnHull(station, 2, 1));
            Assert.That(_ui.TryOpenUi(board, StationMissionConsoleUiKey.Key, reader), Is.True);
            shown = station.Comp.Offers[0];
        });
        await RunSeconds(4);

        await Server.WaitAssertion(() =>
        {
            Assert.That(station.Comp.Offers[0], Is.SameAs(shown), "The offer changed under the cursor");
            _ui.CloseUi(board, StationMissionConsoleUiKey.Key, reader);
        });
        await RunSeconds(4);

        await Server.WaitAssertion(() =>
            Assert.That(
                station.Comp.Offers.Single(),
                Is.Not.SameAs(shown),
                "An old offer must give way to another one"));
    }

    [Test]
    public async Task OffersWaitForTheirConditions()
    {
        var (station, _) = await CreateBoard(LockedStation);
        await RunSeconds(3);
        await Server.WaitAssertion(() => Assert.That(station.Comp.Offers, Is.Empty));

        await Server.AddDummySession();
        await WaitForOffer(station, NeedsPlayer);
        await RunSeconds(3);
        await Server.WaitAssertion(() =>
            Assert.That(IsOffered(station, NeedsTime), Is.False, "It is too early for this mission"));
    }

    [Test]
    public async Task NoOffersRightBeforeAStorm()
    {
        var (station, planet) = await CreateBoard(StormStation);
        await RunSeconds(4);
        await Server.WaitAssertion(() => Assert.That(station.Comp.Offers, Is.Empty));

        // До бури теперь дальше, чем нужно доске: предупреждение начнётся тогда же, но продлится дольше.
        await Server.WaitPost(() => _weather.SetWarningDuration(planet.Owner, TimeSpan.FromMinutes(10)));
        await WaitForOffer(station, Simple);
    }

    [Test]
    public async Task BoardClosesBeforeEvacuation()
    {
        var (station, _) = await CreateBoard(SimpleStation);
        await WaitForOffer(station, Simple);

        await SetEvacuation(TimeSpan.FromMinutes(20));
        await Server.WaitAssertion(() =>
            Assert.That(IsOffered(station, Simple), Is.True, "There is enough time for a mission"));

        await SetEvacuation(TimeSpan.FromMinutes(10));
        await Server.WaitAssertion(() =>
        {
            Assert.That(station.Comp.Offers, Is.Empty);
            Assert.That(_missions.TryAccept(station, Simple, null), Is.False);
        });

        await SetEvacuation(null);
        await WaitForOffer(station, Simple);
    }

    [Test]
    public async Task BoardClosesBeforeAutomaticEvacuation()
    {
        var (station, _) = await CreateBoard(AutoCallStation);
        await WaitForOffer(station, Simple);

        await OverrideCVar(Side.Server, CCVars.EmergencyShuttleAutoCallTime, 100000);
        await RunSeconds(1.5f);

        await Server.WaitAssertion(() => Assert.That(station.Comp.Offers, Is.Empty));
    }

    [Test]
    public async Task AcceptedMissionStandsWhereItWasPromised()
    {
        var (station, _) = await CreateBoard(SimpleStation);
        await WaitForOffer(station, Simple);

        await Server.WaitAssertion(() =>
        {
            var promised = station.Comp.Offers[0].Sites[0].Tile;
            Assert.That(_missions.TryAccept(station, Trio, null), Is.False, "This mission is not on the board");

            var target = Accept(station, Simple).Single();
            using (Assert.EnterMultipleScope())
            {
                Assert.That(GetTile(target), Is.EqualTo(promised));
                Assert.That(IsMarked(station, target), Is.True, "The target is not on the station map");
                Assert.That(station.Comp.Offers, Is.Empty, "A busy station needs no offers");
                Assert.That(_missions.TryAccept(station, Simple, null), Is.False, "The mission has been taken already");
            }
        });
    }

    [Test]
    public async Task OccupiedPlaceIsReplaced()
    {
        var (station, planet) = await CreateBoard(SimpleStation);
        await WaitForOffer(station, Simple);

        Vector2i promised = default;
        await Server.WaitPost(() =>
        {
            promised = station.Comp.Offers[0].Sites[0].Tile;
            SSpawnAtPosition(Mob, new EntityCoordinates(planet, promised + Vector2Helpers.Half));
        });
        await Server.WaitRunTicks(1);

        await Server.WaitAssertion(() =>
        {
            var tile = GetTile(Accept(station, Simple).Single());
            using (Assert.EnterMultipleScope())
            {
                Assert.That(tile, Is.Not.EqualTo(promised));
                AssertWithinReach(planet, tile);
            }
        });
    }

    [Test]
    public async Task SuccessIsRewardedOnceAndFollowedByABreak()
    {
        var mission = await StartMission(TrioStation, Trio);
        var station = mission.Station;
        var other = await StartMission(SimpleStation, Simple);
        var balance = 0;

        await Server.WaitAssertion(() =>
        {
            balance = _cargo.GetBalanceFromAccount(station.Owner, Account);
            _missions.CompleteTarget(mission.Targets[0]);
            _missions.CompleteTarget(mission.Targets[0]);
        });
        await RunSeconds(1.5f);

        await Server.WaitAssertion(() =>
        {
            Assert.That(
                SEntMan.HasComponent<ActiveStationMissionComponent>(station),
                Is.True,
                "One target counted twice");
            Assert.That(IsMarked(station, mission.Targets[0]), Is.False, "A completed target is still on the map");
            _missions.CompleteTarget(mission.Targets[1]);
        });
        await WaitForEnd(station, success: true);

        await Server.WaitAssertion(() =>
        {
            var spare = mission.Targets[2];
            using (Assert.EnterMultipleScope())
            {
                Assert.That(_cargo.GetBalanceFromAccount(station.Owner, Account), Is.EqualTo(balance + 1000));
                Assert.That(SEntMan.Deleted(spare), Is.False, "A spare target must stay in the world");
                Assert.That(SEntMan.HasComponent<MissionTargetComponent>(spare), Is.False);
                Assert.That(IsMarked(station, spare), Is.False);
                Assert.That(SEntMan.HasComponent<ActiveStationMissionComponent>(other.Station),
                    Is.True,
                    "The mission of another station has ended too");
            }
        });

        await RunSeconds(2);
        await Server.WaitAssertion(() => Assert.That(station.Comp.Offers, Is.Empty, "There was no break"));

        await WaitForOffer(station, Simple);
        await RunSeconds(2);
        await Server.WaitAssertion(() =>
            Assert.That(IsOffered(station, Trio), Is.False, "This mission can be completed only once"));
    }

    [Test]
    public async Task TimeoutCostsOnlyTheReward()
    {
        var mission = await StartMission(TimedStation, Timed);
        var station = mission.Station;
        var balance = 0;

        await Server.WaitAssertion(() =>
        {
            balance = _cargo.GetBalanceFromAccount(station.Owner, Account);
            _missions.CompleteTarget(mission.Targets[0]);
        });
        await WaitForEnd(station, success: false);

        await Server.WaitAssertion(() =>
        {
            using (Assert.EnterMultipleScope())
            {
                Assert.That(_cargo.GetBalanceFromAccount(station.Owner, Account), Is.EqualTo(balance));
                Assert.That(SEntMan.Deleted(mission.Targets[0]), Is.False, "A completed target must stay");
                Assert.That(SEntMan.Deleted(mission.Targets[1]), Is.True, "An unfinished prop must disappear");
                Assert.That(SEntMan.Deleted(mission.Targets[2]), Is.False, "A real thing must stay");
                Assert.That(SEntMan.HasComponent<MissionTargetComponent>(mission.Targets[2]), Is.False);
            }
        });

        await WaitForOffer(station, Timed);
    }

    [Test]
    public async Task MissionFailsAsSoonAsItsTargetsAreLost()
    {
        var mission = await StartMission(DeliveryStation, Delivery);

        await Server.WaitPost(() => SDeleteNow(mission.Targets[0]));

        await WaitForEnd(mission.Station, success: false);
    }

    [Test]
    public async Task LostPlanetIsNotAVictory()
    {
        var mission = await StartMission(SimpleStation, Simple);

        await Server.WaitPost(() => SDeleteNow(mission.Planet));

        await WaitForEnd(mission.Station, success: false);
    }

    [Test]
    public async Task DeletedStationReleasesItsTargets()
    {
        var mission = await StartMission(TimedStation, Timed);

        await Server.WaitPost(() => SDeleteNow(mission.Station));
        await Server.WaitRunTicks(1);

        await Server.WaitAssertion(() =>
        {
            var remains = mission.Targets[2];
            using (Assert.EnterMultipleScope())
            {
                Assert.That(SEntMan.Deleted(mission.Targets[0]), Is.True);
                Assert.That(SEntMan.HasComponent<MissionTargetComponent>(remains), Is.False);
                Assert.That(SEntMan.HasComponent<MapMarkerComponent>(remains), Is.False);
            }
        });
    }

    [Test]
    public async Task NeighboursShareOneMarker()
    {
        var mission = await StartMission(NeighboursStation, Neighbours);
        EntityUid marked = default;
        EntityUid other = default;

        await Server.WaitAssertion(() =>
        {
            Assert.That(mission.Targets, Has.Count.EqualTo(2));
            marked = mission.Targets.Single(uid => IsMarked(mission.Station, uid));
            other = mission.Targets.Single(uid => uid != marked);

            _missions.CompleteTarget(marked);
        });
        await RunSeconds(1.5f);

        await Server.WaitAssertion(() =>
        {
            Assert.That(IsMarked(mission.Station, marked), Is.False);
            Assert.That(IsMarked(mission.Station, other), Is.True, "The remaining target is not on the map");
        });
    }

    [Test]
    public async Task TicketsGoToLivingParticipants()
    {
        var mission = await StartMission(SimpleStation, Simple);
        EntityUid winner = default;
        EntityUid wounded = default;
        EntityUid dead = default;
        EntityUid bystander = default;
        EntityUid oldBody = default;
        EntityUid newBody = default;

        await Server.WaitAssertion(() =>
        {
            winner = SpawnCrew(OnGround(0));
            wounded = SpawnCrew(OnGround(1));
            dead = SpawnCrew(OnGround(2));
            bystander = SpawnCrew(OnGround(3));
            oldBody = SpawnCrew(OnGround(4));
            newBody = SSpawnAtPosition(Mob, OnGround(5));

            var target = mission.Targets[0];
            _missions.AddParticipants(target, new List<EntityUid> { winner, wounded, dead, oldBody });
            _mobState.ChangeMobState(wounded, MobState.Critical);
            _mobState.ChangeMobState(dead, MobState.Dead);
            Assert.That(_mind.TryGetMind(oldBody, out var mind, out _), Is.True);
            _mind.TransferTo(mind, newBody);

            _missions.CompleteTarget(target);
        });
        await WaitForEnd(mission.Station, success: true);

        await Server.WaitAssertion(() =>
        {
            using (Assert.EnterMultipleScope())
            {
                Assert.That(CountTickets(winner), Is.EqualTo(Tickets));
                Assert.That(CountTickets(wounded), Is.EqualTo(Tickets), "The wounded one took part too");
                Assert.That(CountTickets(dead), Is.Zero);
                Assert.That(CountTickets(bystander), Is.Zero);
                Assert.That(CountTickets(oldBody), Is.Zero, "The player has left this body");
                Assert.That(CountTickets(newBody), Is.EqualTo(Tickets), "The player continues in this body");
            }
        });

        EntityCoordinates OnGround(int index)
        {
            return new EntityCoordinates(mission.Planet, -20 - 3 * index, 0);
        }
    }

    [Test]
    public async Task PlayersNearATargetAreRemembered()
    {
        var sessions = await Server.AddDummySessions(3);
        var mission = await StartMission(SimpleStation, Simple);
        EntityUid visitor = default;
        EntityUid passerby = default;
        EntityUid worker = default;

        await Server.WaitAssertion(() =>
        {
            var target = _transform.GetWorldPosition(mission.Targets[0]);
            var centre = mission.Planet.Comp.Bounds.Center;
            var away = centre - (target - centre).Normalized() * ParticipantRange;

            visitor = SpawnCrew(new EntityCoordinates(mission.Planet, target));
            passerby = SpawnCrew(new EntityCoordinates(mission.Planet, away));
            worker = SpawnCrew(OnHull(mission.Station, 0, 0));

            Server.PlayerMan.SetAttachedEntity(sessions[0], visitor);
            Server.PlayerMan.SetAttachedEntity(sessions[1], passerby);
            Server.PlayerMan.SetAttachedEntity(sessions[2], worker);
        });
        await RunSeconds(1.5f);

        await Server.WaitPost(() =>
        {
            _transform.SetCoordinates(visitor, OnHull(mission.Station, 4, 4));
            _missions.CompleteTarget(mission.Targets[0]);
        });
        await WaitForEnd(mission.Station, success: true);

        await Server.WaitAssertion(() =>
        {
            using (Assert.EnterMultipleScope())
            {
                Assert.That(
                    CountTickets(visitor),
                    Is.EqualTo(Tickets),
                    "The one who came to the target and left again");
                Assert.That(CountTickets(passerby), Is.Zero, "The one who was too far away");
                Assert.That(CountTickets(worker), Is.Zero, "The one who never left the station");
            }
        });
    }

    private async Task<(Entity<StationMissionsComponent> Station, Entity<PlanetComponent> Planet)> CreateBoard(
        string prototype)
    {
        Entity<StationMissionsComponent> station = default;
        Entity<PlanetComponent> planet = default;
        await Server.WaitAssertion(() =>
            station = SEntity<StationMissionsComponent>(CreateStation(prototype, out planet)));

        return (station, planet);
    }

    /// <summary>
    /// Назначает прибытие эвакуационного шаттла и даёт доске время это заметить.
    /// </summary>
    private async Task SetEvacuation(TimeSpan? arrival)
    {
        await Server.WaitPost(() => _roundEnd.ExpectedCountdownEnd = SGameTiming.CurTime + arrival);
        await RunSeconds(1.5f);
    }

    private float GetDistance(Entity<PlanetComponent> planet, Vector2i tile)
    {
        return _planet.GetStationDistance(planet, tile + Vector2Helpers.Half);
    }

    private void AssertWithinReach(Entity<PlanetComponent> planet, Vector2i tile)
    {
        Assert.That(GetDistance(planet, tile), Is.InRange(PoiMinDistance, PoiMaxDistance));
    }

    /// <summary>
    /// Цели одной миссии стоят рядом с первой, но не вплотную друг к другу.
    /// </summary>
    private static void AssertCluster(List<StationMissionSite> sites)
    {
        Assert.That(sites, Has.Count.EqualTo(3));

        for (var i = 1; i < sites.Count; i++)
        {
            Assert.That((sites[i].Tile - sites[0].Tile).Length, Is.LessThanOrEqualTo(ClusterRadius));

            for (var j = 0; j < i; j++)
            {
                // Два радиуса площадки и промежуток между краями.
                Assert.That((sites[i].Tile - sites[j].Tile).Length, Is.GreaterThan(12f));
            }
        }
    }
}
