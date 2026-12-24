#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server._Sunrise.Missions.Components;
using Content.Server._Sunrise.Planets;
using Content.Server._Sunrise.Planets.Components;
using Content.Server._Sunrise.Scenarios;
using Content.Server._Sunrise.Station;
using Content.Server._Sunrise.Weather;
using Content.Server.GameTicking;
using Content.Server.GameTicking.Presets;
using Content.Server.Maps;
using Content.Server.Mind;
using Content.Server.Power.Components;
using Content.Server.Shuttles.Components;
using Content.Server.Shuttles.Systems;
using Content.Server.Spawners.Components;
using Content.Server.Station.Components;
using Content.Server.Station.Systems;
using Content.Shared._Sunrise.Missions;
using Content.Shared._Sunrise.Scenarios;
using Content.Shared._Sunrise.SunriseCCVars;
using Content.Shared.Access;
using Content.Shared.Access.Systems;
using Content.Shared.Cargo.Components;
using Content.Shared.CCVar;
using Content.Shared.Maps;
using Content.Shared.Physics;
using Content.Shared.Preferences;
using Content.Shared.Roles;
using Content.Shared.Roles.Jobs;
using Content.Shared.Salvage.Fulton;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Sunrise.Scenarios;

/// <summary>
/// Смена на Лаваленде целиком, на настоящей карте: лобби, высадка, поверхность, эвакуация и следующее лобби.
/// </summary>
[TestOf(typeof(ScenarioSystem))]
public sealed class LavalandRoundTest : GameTest
{
    private const string Map = "SunriseLavalandBox";
    private const string Planet = "SunriseLavaland";
    private const string Preset = "SunriseLavalandCalm";

    private static readonly ProtoId<ScenarioPrototype> Scenario = "SunriseLavaland";

    private static readonly ProtoId<JobPrototype> CargoTechnician = "CargoTechnician";
    private static readonly ProtoId<JobPrototype> Courier = "MailCarrier";
    private static readonly ProtoId<JobPrototype> Leader = "SunriseExpeditionLeader";
    private static readonly ProtoId<JobPrototype> Miner = "MiningSpecialist";
    private static readonly ProtoId<JobPrototype> Paramedic = "Paramedic";
    private static readonly ProtoId<JobPrototype> Passenger = "Passenger";

    /// <summary>
    /// Доступ самой роли и прибавка станции, без которой парамедик не вышел бы к раненому.
    /// </summary>
    private static readonly ProtoId<AccessLevelPrototype>[] ParamedicAccess = ["Medical", "External", "Mining"];

    [SidedDependency(Side.Server)] private readonly IGameMapManager _gameMap = default!;
    [SidedDependency(Side.Server)] private readonly AccessReaderSystem _access = default!;
    [SidedDependency(Side.Server)] private readonly DockingSystem _docking = default!;
    [SidedDependency(Side.Server)] private readonly GameTicker _ticker = default!;
    [SidedDependency(Side.Server)] private readonly MindSystem _mind = default!;
    [SidedDependency(Side.Server)] private readonly PlanetSystem _planet = default!;
    [SidedDependency(Side.Server)] private readonly ScenarioSystem _scenario = default!;
    [SidedDependency(Side.Server)] private readonly SharedJobSystem _job = default!;
    [SidedDependency(Side.Server)] private readonly SharedTransformSystem _transform = default!;
    [SidedDependency(Side.Server)] private readonly StationJobsSystem _stationJobs = default!;
    [SidedDependency(Side.Server)] private readonly StationSpawningSystem _stationSpawning = default!;
    [SidedDependency(Side.Server)] private readonly StationSystem _station = default!;
    [SidedDependency(Side.Server)] private readonly TurfSystem _turf = default!;
    [SidedDependency(Side.Server)] private readonly WeatherScheduleSystem _weather = default!;

    public override PoolSettings PoolSettings => new() { InLobby = true, Dirty = true };

    [Test]
    [Description("Plays a short shift on the real map, from the lobby to the ordinary round after it.")]
    public async Task ShiftRunsFromLobbyToEvacuation()
    {
        await Server.WaitPost(() =>
        {
            Server.CfgMan.SetCVar(CCVars.GameMap, string.Empty);
            Server.CfgMan.SetCVar(CCVars.EmergencyShuttleEnabled, true);
            Server.CfgMan.SetCVar(SunriseCCVars.ScenarioEnabled, true);
        });

        var leader = ServerSession!;
        var paramedic = await Server.AddDummySession();
        var miner = await Server.AddDummySession();
        var latecomer = await Server.AddDummySession();
        await RunTicksSync(5);

        (ICommonSession Player, ProtoId<JobPrototype> Job)[] crew =
            [(leader, Leader), (paramedic, Paramedic), (miner, Miner)];

        await StartShift(crew);
        Assert.That(CEntMan.EntityExists(Client.AttachedEntity), Is.True, "The client has not seen its character");

        EntityUid station = default;
        EntityUid hull = default;
        await Server.WaitAssertion(() =>
        {
            AssertRound();

            station = SEntMan.AllEntities<StationPlanetComponent>().Single();
            hull = _station.GetLargestGrid(station)!.Value;

            AssertSurface(station, hull);
            AssertCrew(station, hull, crew);
            AssertParamedicGear(paramedic.AttachedEntity!.Value);
            AssertMissionBoard(station, hull, leader.AttachedEntity!.Value);
            AssertSpawnPoints(station, latecomer);
        });

        await Pair.WaitCommand("callshuttle 0:01");
        await RunSeconds(2);
        await Server.WaitAssertion(() => AssertEvacuation(station, hull));

        await Pair.WaitCommand("golobby");
        await Server.WaitAssertion(AssertNextLobby);
        Assert.That(
            Client.CfgMan.GetCVar(SunriseCCVars.ScenarioCurrent),
            Is.EqualTo(ScenarioPrototype.OrdinaryStation.Id));

        await PlayOrdinaryRound();
    }

    private async Task StartShift((ICommonSession Player, ProtoId<JobPrototype> Job)[] crew)
    {
        await Pair.WaitCommand($"setscenario {Scenario}");

        foreach (var (player, job) in crew)
        {
            await Pair.SetJobPriorities(player.UserId, (Passenger, JobPriority.Never), (job, JobPriority.High));
        }

        await Server.WaitPost(() =>
        {
            foreach (var (player, _) in crew)
            {
                _ticker.ToggleReady(player, true);
            }
        });

        await Pair.WaitCommand("startround");
    }

    private void AssertRound()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(_ticker.RunLevel, Is.EqualTo(GameRunLevel.InRound));
            Assert.That(_scenario.Active, Is.EqualTo(Scenario));
            Assert.That(_gameMap.GetSelectedMap()?.ID, Is.EqualTo(Map));
            Assert.That(_ticker.CurrentPreset?.ID, Is.EqualTo(Preset));
        }
    }

    /// <summary>
    /// Станция стоит на планете, на планете что-то есть, и на ней бывают бури.
    /// </summary>
    private void AssertSurface(EntityUid station, EntityUid hull)
    {
        Assert.That(_planet.TryGetStationPlanet(station, out var planet), Is.True);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(planet.Comp.Profile.Id, Is.EqualTo(Planet));
            Assert.That(planet.Comp.Pois, Is.Not.Empty);
            Assert.That(SComp<TransformComponent>(hull).ParentUid, Is.EqualTo(planet.Owner));

            Assert.That(_weather.GetStage(planet.Owner), Is.EqualTo(WeatherStage.Calm));
            Assert.That(_weather.TryStart(planet.Owner), Is.True, "The planet has no storms");
            Assert.That(_weather.GetStage(planet.Owner), Is.EqualTo(WeatherStage.Warning));
        }
    }

    private void AssertCrew(
        EntityUid station,
        EntityUid hull,
        (ICommonSession Player, ProtoId<JobPrototype> Job)[] crew)
    {
        using (Assert.EnterMultipleScope())
        {
            foreach (var (player, expected) in crew)
            {
                Assert.That(player.AttachedEntity, Is.Not.Null, $"{expected} has not spawned");
                if (player.AttachedEntity is not { } mob)
                    continue;

                _job.MindTryGetJobId(_mind.GetMind(mob), out var job);
                Assert.That(job, Is.EqualTo(expected));
                Assert.That(
                    SComp<TransformComponent>(mob).GridUid,
                    Is.EqualTo(hull),
                    $"{expected} is not on the station");
            }

            Assert.That(_stationJobs.TryGetJobSlot(station, Leader, out var slots), Is.True);
            Assert.That(slots, Is.Zero);
        }
    }

    /// <summary>
    /// Парамедик может выйти за раненым и отправить его на станцию.
    /// </summary>
    private void AssertParamedicGear(EntityUid paramedic)
    {
        var fultons = SEntMan.AllEntities<FultonComponent>()
            .Where(item => _transform.ContainsEntity(paramedic, item.Owner));
        var beacons = SEntMan.AllEntities<FultonBeaconComponent>()
            .Where(item => _transform.ContainsEntity(paramedic, item.Owner));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(_access.FindAccessTags(paramedic), Is.SupersetOf(ParamedicAccess));
            Assert.That(fultons, Is.Not.Empty);
            Assert.That(beacons, Is.Not.Empty);
        }
    }

    /// <summary>
    /// Доску миссий карта не знает, её ставит станция. Пользоваться ею должно быть так же удобно, как консолью заказов.
    /// </summary>
    private void AssertMissionBoard(EntityUid station, EntityUid hull, EntityUid leader)
    {
        var missions = SComp<StationMissionsComponent>(station);
        var board = SEntMan.AllEntities<StationMissionConsoleComponent>().Single().Owner;
        var xform = SComp<TransformComponent>(board);

        var tile = _transform.GetGridOrMapTilePosition(board);
        var front = tile + xform.LocalRotation.GetCardinalDir().ToIntVec();
        var orders = SEntMan.AllEntities<CargoOrderConsoleComponent>()
            .Where(console => SComp<TransformComponent>(console).GridUid == hull)
            .Select(console => _transform.GetGridOrMapTilePosition(console));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(missions.Missions, Is.Not.Empty);
            Assert.That(missions.Status, Is.EqualTo(StationMissionBoardStatus.Open));

            Assert.That(xform.GridUid, Is.EqualTo(hull));
            Assert.That(orders, Has.Some.Matches<Vector2i>(other => (other - tile).LengthSquared == 1f));
            Assert.That(
                _turf.IsTileBlocked(hull, front, CollisionGroup.MobMask),
                Is.False,
                "Nobody can stand in front of the board");
            Assert.That(
                SComp<ApcPowerReceiverComponent>(board).Provider,
                Is.Not.Null,
                "The board is out of reach of any APC");
            Assert.That(_access.IsAllowed(leader, board), Is.True, "The expedition leader cannot accept missions");
        }
    }

    /// <summary>
    /// Для каждой роли карты есть место: своя точка или точка похожей роли, в том числе посреди смены.
    /// </summary>
    private void AssertSpawnPoints(EntityUid station, ICommonSession latecomer)
    {
        var points = GetSpawnTiles(station);
        var fallbacks = SComp<JobSpawnFallbackComponent>(station).Jobs;
        var withoutPoint = SComp<StationJobsComponent>(station).SetupAvailableJobs.Keys
            .Where(job => !points.ContainsKey(job))
            .ToArray();

        // Иначе проверка ниже ничего бы не проверила.
        Assert.That(withoutPoint, Is.SupersetOf(new[] { Leader, Courier }));

        using (Assert.EnterMultipleScope())
        {
            foreach (var job in withoutPoint)
            {
                ProtoId<JobPrototype>? similar = null;
                if (fallbacks.TryGetValue(job, out var others) && others.Any(points.ContainsKey))
                    similar = others.First(points.ContainsKey);

                Assert.That(similar, Is.Not.Null, $"{job} has no spawn point on {Map} and no fallback");
                if (similar is not { } expected)
                    continue;

                var mob = _stationSpawning.SpawnPlayerCharacterOnStation(station,
                    job,
                    new HumanoidCharacterProfile(),
                    spawnPointType: SpawnPointType.Job);
                Assert.That(points[expected],
                    Does.Contain(_transform.GetGridOrMapTilePosition(mob!.Value)),
                    $"{job} is not at the point of {expected}");
            }

            _ticker.MakeJoinGame(latecomer, station, Courier);
            Assert.That(latecomer.AttachedEntity, Is.Not.Null);
            if (latecomer.AttachedEntity is { } courier)
                Assert.That(points[CargoTechnician], Does.Contain(_transform.GetGridOrMapTilePosition(courier)));
        }
    }

    private Dictionary<ProtoId<JobPrototype>, HashSet<Vector2i>> GetSpawnTiles(EntityUid station)
    {
        var tiles = new Dictionary<ProtoId<JobPrototype>, HashSet<Vector2i>>();

        foreach (var (uid, point) in SEntMan.AllEntities<SpawnPointComponent>())
        {
            if (point.SpawnType == SpawnPointType.Job)
                Add(uid, point.Job);
        }

        foreach (var (uid, point) in SEntMan.AllEntities<ContainerSpawnPointComponent>())
        {
            Add(uid, point.Job);
        }

        return tiles;

        void Add(EntityUid uid, ProtoId<JobPrototype>? job)
        {
            if (job is not { } id || _station.GetOwningStation(uid) != station)
                return;

            if (!tiles.TryGetValue(id, out var found))
                tiles[id] = found = new HashSet<Vector2i>();

            found.Add(_transform.GetGridOrMapTilePosition(uid));
        }
    }

    private void AssertEvacuation(EntityUid station, EntityUid hull)
    {
        var shuttle = SComp<StationEmergencyShuttleComponent>(station).EmergencyShuttle!.Value;
        var neighbours = _docking.GetDocks(shuttle)
            .Select(dock => dock.Comp.DockedWith)
            .OfType<EntityUid>()
            .Select(dock => SComp<TransformComponent>(dock).GridUid);

        Assert.That(neighbours, Does.Contain(hull), "The evacuation shuttle has not docked with the station");
    }

    private void AssertNextLobby()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(_ticker.RunLevel, Is.EqualTo(GameRunLevel.PreRoundLobby));
            Assert.That(_scenario.Active, Is.Null);
            Assert.That(_scenario.Selected, Is.EqualTo(ScenarioPrototype.OrdinaryStation));
            Assert.That(_ticker.Preset?.ID, Is.Not.EqualTo(Preset));
        }
    }

    /// <summary>
    /// После Лаваленда идёт обычный раунд, и планеты в нём нет.
    /// Начало раунда ещё и забывает о прилетевшем шаттле, который иначе достался бы следующему тесту.
    /// </summary>
    private async Task PlayOrdinaryRound()
    {
        await Server.WaitPost(() =>
        {
            Server.CfgMan.SetCVar(CCVars.EmergencyShuttleEnabled, false);
            Server.CfgMan.SetCVar(CCVars.GameMap, PoolManager.TestMap);

            // Случайному режиму могло бы не хватить игроков, и раунд бы не начался.
            _ticker.SetGamePreset((GamePresetPrototype?) null);
        });
        await Pair.WaitCommand("startround");

        await Server.WaitAssertion(() =>
        {
            using (Assert.EnterMultipleScope())
            {
                Assert.That(_ticker.RunLevel, Is.EqualTo(GameRunLevel.InRound));
                Assert.That(_scenario.Active, Is.EqualTo(ScenarioPrototype.OrdinaryStation));
                Assert.That(SEntMan.AllEntities<PlanetComponent>(), Is.Empty);
            }
        });

        await Pair.WaitCommand("golobby");
    }
}
