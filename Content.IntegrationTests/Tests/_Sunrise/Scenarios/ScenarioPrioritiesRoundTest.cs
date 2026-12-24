#nullable enable
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server._Sunrise.Scenarios;
using Content.Server.GameTicking;
using Content.Server.GameTicking.Presets;
using Content.Server.Mind;
using Content.Server.Preferences.Managers;
using Content.Shared._Sunrise.Scenarios;
using Content.Shared._Sunrise.SunriseCCVars;
using Content.Shared.CCVar;
using Content.Shared.Preferences;
using Content.Shared.Roles;
using Content.Shared.Roles.Jobs;
using Robust.Shared.GameObjects;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Sunrise.Scenarios;

/// <summary>
/// Какие приоритеты ролей действуют в раунде со сценарием.
/// </summary>
[TestOf(typeof(GameTicker))]
public sealed class ScenarioPrioritiesRoundTest : GameTest
{
    private const string Map = "SunriseTestScenarioPrioritiesMap";

    private const string Current = "SunriseTestRoundCurrentScenario";
    private const string Next = "SunriseTestRoundNextScenario";

    private static readonly ProtoId<JobPrototype> Passenger = "Passenger";
    private static readonly ProtoId<JobPrototype> Engineer = "StationEngineer";
    private static readonly ProtoId<JobPrototype> Cargo = "CargoTechnician";

    [TestPrototypes]
    private static readonly string Prototypes = $@"
- type: gameMap
  id: {Map}
  mapName: {Map}
  mapPath: /Maps/Test/empty.yml
  minPlayers: 0
  stations:
    Empty:
      stationProto: StandardNanotrasenStation
      components:
        - type: StationNameSetup
          mapNameTemplate: ""Empty""
        - type: StationJobs
          availableJobs:
            {Passenger}: [ -1, -1 ]
            {Engineer}: [ -1, -1 ]
            {Cargo}: [ -1, -1 ]

- type: scenario
  id: {Current}
  name: job-name-engineer
  description: job-description-engineer
  votable: false
  jobs: [ {Passenger}, {Engineer}, {Cargo} ]

- type: scenario
  id: {Next}
  name: job-name-cargotech
  description: job-description-cargotech
  votable: false
  jobs: [ {Passenger}, {Engineer}, {Cargo} ]
";

    [SidedDependency(Side.Server)] private readonly IServerPreferencesManager _preferences = default!;
    [SidedDependency(Side.Server)] private readonly GameTicker _ticker = default!;
    [SidedDependency(Side.Server)] private readonly MindSystem _mind = default!;
    [SidedDependency(Side.Server)] private readonly ScenarioSystem _scenario = default!;
    [SidedDependency(Side.Server)] private readonly SharedJobSystem _job = default!;

    public override PoolSettings PoolSettings => new() { InLobby = true };

    [Test]
    public async Task RoundStartUsesScenarioPriorities()
    {
        var player = ServerSession!;
        await SetPriorities(player, (Current, Engineer));
        var saved = _preferences.GetPreferences(player.UserId).SelectedCharacter.Clone();

        await StartRound(Current);
        AssertJob(player, Engineer);
        await Server.WaitPost(() => _ticker.RestartRound());

        // Профиль с приоритетами сценария живёт только в раунде и в настройки игрока не попадает.
        Assert.That(_preferences.GetPreferences(player.UserId).SelectedCharacter.MemberwiseEquals(saved), Is.True);
    }

    [Test]
    public async Task RoundStartInheritsOrdinaryPriorities()
    {
        var player = ServerSession!;
        await SetPriorities(player, (Current, Engineer));

        await StartRound(Next);
        AssertJob(player, Passenger);
        await Server.WaitPost(() => _ticker.RestartRound());
    }

    [Test]
    public async Task LateJoinUsesRunningScenario()
    {
        var latecomer = await Server.AddDummySession();
        await RunTicksSync(5);
        await SetPriorities(latecomer, (Current, Engineer), (Next, Cargo));

        await StartRound(Current);
        await Server.WaitAssertion(() =>
        {
            Assert.That(latecomer.AttachedEntity, Is.Null);
            Assert.That(_scenario.TrySelect(Next, 1, out var reason), Is.True, reason);
            Assert.That(_scenario.Selected, Is.EqualTo(Next));

            _ticker.MakeJoinGame(latecomer, EntityUid.Invalid);
        });
        await RunTicksSync(5);

        AssertJob(latecomer, Engineer);
        await Server.WaitPost(() => _ticker.RestartRound());
    }

    /// <summary>
    /// Ставит высокий приоритет пассажиру на обычной станции и по одной роли в указанных сценариях.
    /// </summary>
    private async Task SetPriorities(
        ICommonSession player,
        params (ProtoId<ScenarioPrototype> Scenario, ProtoId<JobPrototype> Job)[] priorities)
    {
        // После этого вызова TestPair сам сбросит профиль игрока в конце теста.
        await Pair.SetJobPriorities(player.UserId, (Passenger, JobPriority.High));

        var profile = _preferences.GetPreferences(player.UserId).SelectedCharacter;
        foreach (var (scenario, job) in priorities)
        {
            profile = profile.WithScenarioJobPriorities(scenario, new() { [job] = JobPriority.High });
        }

        await Server.WaitPost(() => _preferences.SetProfile(player.UserId, 0, profile).Wait());
    }

    private async Task StartRound(ProtoId<ScenarioPrototype> scenario)
    {
        await Server.WaitAssertion(() =>
        {
            Server.CfgMan.SetCVar(CCVars.GameMap, Map);
            Server.CfgMan.SetCVar(SunriseCCVars.ScenarioEnabled, true);
            Assert.That(_scenario.TrySelect(scenario, 1, out var reason), Is.True, reason);

            // Режим мог бы сделать игрока антагонистом и заменить ему роль.
            _ticker.SetGamePreset((GamePresetPrototype?) null);
            _ticker.ToggleReady(ServerSession!, true);
            _ticker.StartRound();

            Assert.That(_scenario.Active, Is.EqualTo(scenario));
        });
        await RunTicksSync(10);
    }

    private void AssertJob(ICommonSession player, ProtoId<JobPrototype> expected)
    {
        Assert.That(player.AttachedEntity, Is.Not.Null);
        Assert.That(_job.MindTryGetJobId(_mind.GetMind(player.AttachedEntity!.Value), out var job), Is.True);
        Assert.That(job, Is.EqualTo(expected));
    }
}
