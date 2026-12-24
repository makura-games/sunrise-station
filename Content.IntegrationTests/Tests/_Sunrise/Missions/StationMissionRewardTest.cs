#nullable enable
using System.Collections.Generic;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server._Sunrise.Missions;
using Content.Server._Sunrise.Missions.Rewards;
using Content.Server._Sunrise.Weather;
using Content.Server.Cargo.Systems;
using Content.Server.Station.Systems;
using Content.Shared.Research.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._Sunrise.Missions;

/// <summary>
/// Награды миссий на станции, у которой для них всё есть, и на станции, у которой нет ничего.
/// </summary>
[TestOf(typeof(StationMissionReward))]
public sealed class StationMissionRewardTest : MissionFixture
{
    private const string RichStation = "SunriseStationMissionRewardTestRichStation";
    private const string Generous = "SunriseStationMissionRewardTestGenerous";

    private const string Crate = "CrateGenericSteel";
    private const string BuyPallet = "CargoPalletBuy";
    private const string SellPallet = "CargoPalletSell";
    private const string ResearchServer = "ResearchAndDevelopmentServer";

    private const string Cargo = "Cargo";
    private const string Medical = "Medical";
    private const string Miner = "MiningSpecialist";
    private const string Paramedic = "Paramedic";

    [TestPrototypes]
    private static readonly string Prototypes = $@"
- type: stationMission
  id: {Generous}
  {Texts}
  targets:
  - poi: {Poi}
    marker: {Text}
  rewards:
  - !type:MoneyReward
    amount: 1000
    account: {Medical}
  - !type:MoneyReward
    amount: 1000
  - !type:JobSlotsReward
    slots:
      {Miner}: 1
      {Paramedic}: 2
  - !type:ResearchPointsReward
    points: 3000
  - !type:StormWarningReward
    duration: 10m
  - !type:DeliveryReward
    entities:
    - {Crate}
    - {Crate}
    - {Crate}

- type: planetProfile
  id: SunriseStationMissionRewardTestPlanet
  name: sunrise-planets-lavaland-name
  preloadRange: 8
  zones:
  - id: Plain
    biome: SunriseMissionTestPlain
  atmosphere:
    volume: 2500
  components:
  - type: WeatherSchedule
    entries: []

- type: entity
  id: {RichStation}
  parent: {PlainStation}
  components:
  - type: StationPlanet
    profile: SunriseStationMissionRewardTestPlanet
  - type: StationBankAccount
    increasePerSecond: 0
  - type: StationJobs
    availableJobs:
      {Miner}: [ 1, 1 ]
";

    [SidedDependency(Side.Server)] private readonly CargoSystem _cargo = default!;
    [SidedDependency(Side.Server)] private readonly StationJobsSystem _jobs = default!;

    [Test]
    [RunOnSide(Side.Server)]
    public void StationGetsEveryReward()
    {
        var other = CreateStation(RichStation, out _);
        var station = CreateStation(RichStation, out var planet);

        // Сервер чужой станции появился раньше, поэтому и попадается первым.
        var otherServer = SSpawnAtPosition(ResearchServer, OnHull(other, 2, 2));
        var server = SSpawnAtPosition(ResearchServer, OnHull(station, 2, 2));
        var cargo = _cargo.GetBalanceFromAccount(station, Cargo);
        var medical = _cargo.GetBalanceFromAccount(station, Medical);
        var otherMedical = _cargo.GetBalanceFromAccount(other, Medical);

        Reward(station);

        using (Assert.EnterMultipleScope())
        {
            // Общая сумма делится как доход карго: половина ему, остальное поровну пяти отделам.
            Assert.That(_cargo.GetBalanceFromAccount(station, Cargo) - cargo, Is.EqualTo(500));
            Assert.That(_cargo.GetBalanceFromAccount(station, Medical) - medical, Is.EqualTo(1000 + 100));
            Assert.That(
                _cargo.GetBalanceFromAccount(other, Medical),
                Is.EqualTo(otherMedical),
                "Another station was paid");

            Assert.That(CountSlots(station, Miner), Is.EqualTo(2));
            Assert.That(CountSlots(station, Paramedic), Is.EqualTo(2), "The job that the station did not have");

            Assert.That(SComp<ResearchServerComponent>(server).Points, Is.EqualTo(3000));
            Assert.That(SComp<ResearchServerComponent>(otherServer).Points, Is.Zero, "Another station got the points");

            Assert.That(SComp<WeatherScheduleComponent>(planet).WarningDuration, Is.EqualTo(TimeSpan.FromMinutes(10)));
        }
    }

    [Test]
    [RunOnSide(Side.Server)]
    public void StationWithoutTheNeededPartsIsSkipped()
    {
        var station = CreateStation(PlainStation, out _);

        Assert.DoesNotThrow(() => Reward(station));
        Assert.That(FindCrates(), Is.Empty, "There is nowhere to put the cargo");
    }

    [Test]
    [TestOf(typeof(DeliveryReward))]
    [RunOnSide(Side.Server)]
    public void CargoGoesToFreePalletsAndThenToTheBoard()
    {
        var station = CreateStation(PlainStation, out _);
        SSpawnAtPosition(SellPallet, OnHull(station, 0, 0));
        SSpawnAtPosition(BuyPallet, OnHull(station, 0, 2));
        SSpawnAtPosition(BuyPallet, OnHull(station, 0, 4));
        SSpawnAtPosition(Crate, OnHull(station, 0, 4));

        // У доски в углу корпуса пол есть только с двух сторон.
        SSpawnAtPosition(Board, OnHull(station, 4, 4));

        Reward(station);

        Assert.That(FindCrates(),
            Is.EquivalentTo(new[]
            {
                new Vector2i(0, 4),
                new Vector2i(0, 2),
                new Vector2i(4, 3),
                new Vector2i(3, 4),
            }));
    }

    private void Reward(EntityUid station)
    {
        var args = new StationMissionRewardArgs(station, Array.Empty<EntityUid>(), SEntMan);
        foreach (var reward in SProtoMan.Index<StationMissionPrototype>(Generous).Rewards)
        {
            reward.Apply(args);
        }
    }

    private int? CountSlots(EntityUid station, string job)
    {
        Assert.That(_jobs.TryGetJobSlot(station, job, out var slots), Is.True, $"The station has no job {job}");
        return slots;
    }

    /// <summary>
    /// Клетки корпуса, на которых стоят ящики.
    /// </summary>
    private List<Vector2i> FindCrates()
    {
        var tiles = new List<Vector2i>();
        var entities = SEntMan.EntityQueryEnumerator<MetaDataComponent>();
        while (entities.MoveNext(out var uid, out var meta))
        {
            if (meta.EntityPrototype?.ID == Crate)
                tiles.Add(GetTile(uid) - Hull.BottomLeft);
        }

        return tiles;
    }
}
