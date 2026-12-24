#nullable enable
using System.Linq;
using Content.Client.Lobby;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server._Sunrise.RoundEndVote;
using Content.Server._Sunrise.Scenarios;
using Content.Server.GameTicking;
using Content.Server.GameTicking.Presets;
using Content.Server.Maps;
using Content.Server.Voting;
using Content.Server.Voting.Managers;
using Content.Shared._Sunrise.Scenarios;
using Content.Shared._Sunrise.SunriseCCVars;
using Content.Shared.CCVar;
using Content.Shared.Maps;
using Content.Shared.Voting;
using Robust.Client.State;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;

namespace Content.IntegrationTests.Tests._Sunrise.Scenarios;

/// <summary>
/// Путь сценария от выбора в лобби до начала и перезапуска раунда.
/// </summary>
[TestOf(typeof(ScenarioSystem))]
public sealed class ScenarioRoundTest : GameTest
{
    private const string OrdinaryMap = "SunriseTestScenarioOrdinaryMap";
    private const string OrdinaryMapPool = "SunriseTestScenarioOrdinaryMapPool";
    private const string OrdinaryPreset = "SunriseTestScenarioOrdinaryPreset";
    private const string OrdinaryVotePreset = "SunriseTestScenarioOrdinaryVotePreset";
    private const string OrdinaryPresetPool = "SunriseTestScenarioOrdinaryPresetPool";

    private const string Scenario = "SunriseTestScenario";
    private const string ScenarioName = "job-name-chef";
    private const string ScenarioMap = "SunriseTestScenarioMap";
    private const string ScenarioMapPool = "SunriseTestScenarioMapPool";
    private const string ScenarioPreset = "SunriseTestScenarioPreset";
    private const string ScenarioVotePreset = "SunriseTestScenarioVotePreset";
    private const string ScenarioPresetPool = "SunriseTestScenarioPresetPool";
    private const string ScenarioRule = "SunriseTestScenarioRule";

    private const string SoloScenario = "SunriseTestScenarioSolo";
    private const string SoloMap = "SunriseTestScenarioSoloMap";
    private const string SoloMapPool = "SunriseTestScenarioSoloMapPool";

    private const string DuoScenario = "SunriseTestScenarioDuo";
    private const string DuoMap = "SunriseTestScenarioDuoMap";
    private const string DuoMapPool = "SunriseTestScenarioDuoMapPool";

    private const string CrowdScenario = "SunriseTestScenarioCrowd";
    private const string CrowdPreset = "SunriseTestScenarioCrowdPreset";
    private const string CrowdRule = "SunriseTestScenarioCrowdRule";

    private const string FallbackScenario = "SunriseTestScenarioFallback";
    private const string BrokenScenario = "SunriseTestScenarioBroken";

    private const string ScenarioVote = "sunrise-scenario-vote-title";
    private const string MapVote = "ui-vote-map-title";
    private const string PresetVote = "ui-vote-gamemode-title";

    private static readonly string Ordinary = ScenarioPrototype.OrdinaryStation.Id;

    [TestPrototypes]
    private static readonly string Prototypes = $@"
{GetMapYaml(OrdinaryMap, 0, 200)}
{GetMapYaml(ScenarioMap, 0, 200)}
{GetMapYaml(SoloMap, 0, 1)}
{GetMapYaml(DuoMap, 2, 200)}

- type: gameMapPool
  id: {OrdinaryMapPool}
  maps: [ {OrdinaryMap} ]

- type: gameMapPool
  id: {ScenarioMapPool}
  maps: [ {ScenarioMap}, {SoloMap} ]

- type: gameMapPool
  id: {SoloMapPool}
  maps: [ {SoloMap} ]

- type: gameMapPool
  id: {DuoMapPool}
  maps: [ {DuoMap} ]

- type: entity
  id: {ScenarioRule}
  parent: BaseGameRule
  categories: [ GameRules ]

- type: entity
  id: {CrowdRule}
  parent: BaseGameRule
  categories: [ GameRules ]
  components:
  - type: GameRule
    minPlayers: 10

- type: gamePreset
  id: {OrdinaryPreset}
  name: greenshift-title
  description: greenshift-description
  showInVote: true

- type: gamePreset
  id: {OrdinaryVotePreset}
  name: sandbox-title
  description: sandbox-description
  showInVote: true

- type: gamePreset
  id: {ScenarioPreset}
  name: extended-title
  description: extended-description
  showInVote: true

- type: gamePreset
  id: {ScenarioVotePreset}
  name: survival-title
  description: extended-description
  showInVote: true

- type: gamePreset
  id: {CrowdPreset}
  name: traitor-title
  description: extended-description
  rules: [ {CrowdRule} ]

- type: gamePresetPool
  id: {OrdinaryPresetPool}
  presets:
    {OrdinaryPreset}: {{ min: 0, max: 200 }}
    {OrdinaryVotePreset}: {{ min: 0, max: 200 }}

- type: gamePresetPool
  id: {ScenarioPresetPool}
  presets:
    {ScenarioPreset}: {{ min: 0, max: 200 }}
    {ScenarioVotePreset}: {{ min: 0, max: 200 }}

- type: scenario
  id: {Scenario}
  name: {ScenarioName}
  description: job-description-chef

- type: scenarioRound
  id: {Scenario}
  mapPool: {ScenarioMapPool}
  presetPool: {ScenarioPresetPool}
  defaultPreset: {ScenarioPreset}
  rules: [ {ScenarioRule} ]

- type: scenario
  id: {SoloScenario}
  name: job-name-mime
  description: job-description-mime

- type: scenarioRound
  id: {SoloScenario}
  mapPool: {SoloMapPool}
  defaultPreset: {ScenarioPreset}

- type: scenario
  id: {DuoScenario}
  name: job-name-lawyer
  description: job-description-lawyer

- type: scenarioRound
  id: {DuoScenario}
  mapPool: {DuoMapPool}
  presetPool: {ScenarioPresetPool}
  defaultPreset: {ScenarioPreset}

- type: scenario
  id: {CrowdScenario}
  name: job-name-clown
  description: job-description-clown

- type: scenarioRound
  id: {CrowdScenario}
  minPlayers: 2

- type: scenario
  id: {FallbackScenario}
  name: job-name-botanist
  description: job-description-botanist

- type: scenarioRound
  id: {FallbackScenario}
  defaultPreset: {CrowdPreset}
  fallbackPresets: [ {ScenarioPreset} ]
  rules: [ {ScenarioRule} ]

- type: scenario
  id: {BrokenScenario}
  name: job-name-bartender
  description: job-description-bartender

- type: scenarioRound
  id: {BrokenScenario}
  defaultPreset: {CrowdPreset}
  fallbackPresets: [ {CrowdPreset} ]
";

    [SidedDependency(Side.Server)] private readonly IGameMapManager _gameMap = default!;
    [SidedDependency(Side.Server)] private readonly ILocalizationManager _loc = default!;
    [SidedDependency(Side.Server)] private readonly IVoteManager _vote = default!;
    [SidedDependency(Side.Server)] private readonly GameTicker _ticker = default!;
    [SidedDependency(Side.Server)] private readonly RoundEndVoteSystem _roundEndVote = default!;
    [SidedDependency(Side.Server)] private readonly ScenarioSystem _scenario = default!;
    [SidedDependency(Side.Server)] private readonly ScenarioVoteSystem _scenarioVote = default!;
    [SidedDependency(Side.Client)] private readonly ILocalizationManager _clientLoc = default!;
    [SidedDependency(Side.Client)] private readonly IStateManager _clientState = default!;

    public override PoolSettings PoolSettings => new() { InLobby = true };

    [SetUp]
    public async Task PrepareLobby()
    {
        await Server.WaitPost(() =>
        {
            var cfg = Server.CfgMan;
            cfg.SetCVar(CCVars.GameMap, string.Empty);
            cfg.SetCVar(CCVars.GameMapPool, OrdinaryMapPool);
            cfg.SetCVar(CCVars.GameLobbyDefaultPreset, OrdinaryPreset);
            cfg.SetCVar(SunriseCCVars.ScenarioEnabled, true);
            cfg.SetCVar(SunriseCCVars.ScenarioVoteEnabled, true);
            cfg.SetCVar(SunriseCCVars.RunMapVoteAfterRestart, true);
            cfg.SetCVar(SunriseCCVars.RunPresetVoteAfterRestart, true);

            // Голосование нулевой длительности заканчивается в следующем тике.
            cfg.SetCVar(SunriseCCVars.ScenarioVoteDuration, 0);
            cfg.SetCVar(CCVars.VoteTimerMap, 0);
            cfg.SetCVar(CCVars.VoteTimerPreset, 0);

            // Сыгранные карты и режимы не попадают в голосование, а список переживает перезапуск раунда.
            _gameMap.ClearExcludedMaps();
            _ticker.ClearExcludedPresets();

            _ticker.ResetGamePreset();
            _ticker.RestartRound();
        });
        await RunUntilSynced();
    }

    [TearDown]
    public async Task CleanUpLobby()
    {
        // Голосования тоже переживают перезапуск раунда, поэтому даём им закончиться.
        await RunTicksSync(5);
        await Server.WaitPost(() =>
        {
            Server.CfgMan.SetCVar(SunriseCCVars.ScenarioEnabled, false);
            Server.CfgMan.SetCVar(CCVars.GameLobbyEnabled, true);
            _ticker.PauseStart(false);
            _ticker.SetGamePreset((GamePresetPrototype?) null);
            _ticker.RestartRound();
        });
    }

    [Test]
    public async Task DisabledScenariosKeepOrdinaryVotes()
    {
        await Server.WaitAssertion(() =>
        {
            Server.CfgMan.SetCVar(SunriseCCVars.ScenarioDefault, Scenario);
            Server.CfgMan.SetCVar(SunriseCCVars.GamePresetPool, ScenarioPresetPool);
            Server.CfgMan.SetCVar(SunriseCCVars.ScenarioEnabled, false);

            _roundEndVote.StartRoundEndVotes();

            using (Assert.EnterMultipleScope())
            {
                Assert.That(_scenario.TrySelect(Scenario, 1, out _), Is.False);
                Assert.That(HasVote(ScenarioVote), Is.False);
                Assert.That(GetMapOptions(), Is.EquivalentTo(new[] { OrdinaryMap }));

                // Голосования за карту и режим начинаются сразу, как и без сценариев.
                Assert.That(_vote.ActiveVotes.Count(), Is.EqualTo(2));
            }
        });
    }

    [Test]
    public async Task DisabledScenariosKeepOrdinaryRound()
    {
        await Server.WaitPost(() =>
        {
            Server.CfgMan.SetCVar(SunriseCCVars.ScenarioEnabled, false);
            _gameMap.SelectMap(ScenarioMap);
        });

        await Pair.WaitCommand("startround");
        AssertRound(Ordinary, ScenarioMapPool, OrdinaryPreset);
    }

    [Test]
    public async Task CommandRunsScenarioForGivenRounds()
    {
        await Pair.WaitCommand($"setscenario {Scenario} 2");

        for (var i = 0; i < 2; i++)
        {
            Assert.That(Client.CfgMan.GetCVar(SunriseCCVars.ScenarioCurrent), Is.EqualTo(Scenario));

            await Pair.WaitCommand("startround");
            AssertRound(Scenario, ScenarioMapPool, ScenarioPreset);

            await Pair.WaitCommand("golobby");
        }

        Assert.That(Client.CfgMan.GetCVar(SunriseCCVars.ScenarioCurrent), Is.EqualTo(Ordinary));

        await Pair.WaitCommand("startround");
        AssertRound(Ordinary, OrdinaryMapPool, OrdinaryPreset);
    }

    [Test]
    public async Task DefaultScenarioRunsWithoutLobby()
    {
        await Server.WaitPost(() =>
        {
            Server.CfgMan.SetCVar(SunriseCCVars.ScenarioDefault, Scenario);
            Server.CfgMan.SetCVar(CCVars.GameLobbyEnabled, false);
            _ticker.RestartRound();
        });

        AssertRound(Scenario, ScenarioMapPool, ScenarioPreset);
    }

    [Test]
    public async Task AdminPresetKeepsScenario()
    {
        await Pair.WaitCommand($"setscenario {Scenario}");
        await Pair.WaitCommand($"setgamepreset {OrdinaryPreset}");

        await Pair.WaitCommand("startround");
        AssertRound(Scenario, ScenarioMapPool, OrdinaryPreset);
    }

    [TestCase("setmap")]
    [TestCase("forcemap")]
    public async Task AdminPresetStaysAfterChosenMap(string command)
    {
        await Pair.WaitCommand($"{command} {ScenarioMap}");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(_ticker.Preset?.ID, Is.EqualTo(ScenarioPreset));
            Assert.That(Client.CfgMan.GetCVar(SunriseCCVars.ScenarioCurrent), Is.EqualTo(Scenario));
        }

        await Pair.WaitCommand($"setgamepreset {OrdinaryPreset}");
        await Pair.WaitCommand("startround");
        AssertRound(Scenario, ScenarioMapPool, OrdinaryPreset);
    }

    [Test]
    public async Task ReturnToOrdinaryStationDropsScenarioMapAndPreset()
    {
        await Pair.WaitCommand($"setscenario {Scenario}");
        await Server.WaitPost(() => _gameMap.SelectMap(ScenarioMap));
        await Pair.WaitCommand($"setscenario {Ordinary}");

        await Pair.WaitCommand("startround");
        AssertRound(Ordinary, OrdinaryMapPool, OrdinaryPreset);
    }

    [Test]
    public async Task ForcedMapDecidesScenario()
    {
        await Server.WaitAssertion(() =>
        {
            Server.CfgMan.SetCVar(CCVars.GameMap, ScenarioMap);
            Assert.That(_scenarioVote.TryStartVote(() => { }), Is.False);
        });
        await Pair.WaitCommand("startround");
        AssertRound(Scenario, ScenarioMapPool, ScenarioPreset);

        await Pair.WaitCommand("golobby");
        await Server.WaitPost(() => Server.CfgMan.SetCVar(CCVars.GameMap, OrdinaryMap));
        await Pair.WaitCommand($"setscenario {Scenario}");
        await Pair.WaitCommand("startround");
        AssertRound(Ordinary, OrdinaryMapPool, OrdinaryPreset);
    }

    [Test]
    public async Task ScenarioWithoutFittingMapIsReplaced()
    {
        await Pair.WaitCommand($"setscenario {SoloScenario}");
        Assert.That(_scenario.Selected.Id, Is.EqualTo(SoloScenario));

        // Карта рассчитана на одного игрока.
        await Server.AddDummySession();
        await Pair.WaitCommand("startround");

        AssertRound(Ordinary, OrdinaryMapPool, OrdinaryPreset);
        await Server.WaitAssertion(() => Assert.That(_scenario.CanSelect(SoloScenario, out _), Is.False));
    }

    [Test]
    public async Task ScenarioWithoutFittingMapVotesForOrdinaryPresets()
    {
        var second = await Server.AddDummySession();
        await Pair.WaitCommand($"setscenario {DuoScenario}");
        await Server.RemoveDummySession(second);

        await Server.WaitAssertion(() =>
        {
            Assert.That(_scenario.Selected.Id, Is.EqualTo(DuoScenario));
            Server.CfgMan.SetCVar(SunriseCCVars.GamePresetPool, OrdinaryPresetPool);
            Server.CfgMan.SetCVar(SunriseCCVars.StorytellerEnabled, false);
            _roundEndVote.StartRoundEndVotes();

            Assert.That(GetPresetOptions(), Is.EquivalentTo(new[] { OrdinaryPreset, OrdinaryVotePreset }));
            CastVote(GetVote(PresetVote), OrdinaryVotePreset);
        });
        await RunTicksSync(1);

        await Pair.WaitCommand("startround");
        AssertRound(Ordinary, OrdinaryMapPool, OrdinaryVotePreset);
    }

    [Test]
    public async Task VotedScenarioPresetLeavesWithScenario()
    {
        await Pair.WaitCommand("startround");
        await Pair.WaitCommand($"setscenario {Scenario}");
        await Server.WaitAssertion(() =>
        {
            _vote.CreateStandardVote(null, StandardVoteType.Preset);
            CastVote(GetVote(PresetVote), ScenarioVotePreset);
        });
        await RunTicksSync(1);
        Assert.That(_ticker.Preset?.ID, Is.EqualTo(ScenarioVotePreset));

        await Pair.WaitCommand($"setscenario {Ordinary}");
        await Pair.WaitCommand("golobby");
        await Pair.WaitCommand("startround");
        AssertRound(Ordinary, OrdinaryMapPool, OrdinaryPreset);
    }

    [Test]
    public async Task ChoiceAfterMapsAreLoadedWaitsForNextRound()
    {
        await LoadLobbyMaps();
        await Pair.WaitCommand($"setscenario {Scenario}");
        Assert.That(Client.CfgMan.GetCVar(SunriseCCVars.ScenarioCurrent), Is.EqualTo(Ordinary));

        await Pair.WaitCommand("startround");
        AssertRound(Ordinary, OrdinaryMapPool, OrdinaryPreset);

        await Pair.WaitCommand("golobby");
        await Pair.WaitCommand("startround");
        AssertRound(Scenario, ScenarioMapPool, ScenarioPreset);
    }

    [Test]
    public async Task FallbackPresetKeepsScenario()
    {
        await Pair.WaitCommand($"setscenario {FallbackScenario}");
        await Pair.WaitCommand("startround");
        AssertRound(FallbackScenario, OrdinaryMapPool, ScenarioPreset);

        // Запасной режим сценария не должен достаться обычной станции.
        await Pair.WaitCommand("golobby");
        await Pair.WaitCommand("startround");
        AssertRound(Ordinary, OrdinaryMapPool, OrdinaryPreset);
    }

    [Test]
    public async Task FailedStartReturnsToOrdinaryStation()
    {
        await Pair.WaitCommand($"setscenario {BrokenScenario} 2");
        await Pair.WaitCommand("startround");
        Assert.That(_ticker.RunLevel, Is.EqualTo(GameRunLevel.PreRoundLobby));

        // Новое голосование снова могло бы выбрать сценарий, который не начинается.
        await Server.WaitAssertion(() => Assert.That(_scenarioVote.TryStartVote(() => { }), Is.False));

        await Pair.WaitCommand("startround");
        AssertRound(Ordinary, OrdinaryMapPool, OrdinaryPreset);
    }

    [Test]
    public async Task FailedStartKeepsChoiceForNextRound()
    {
        await Pair.WaitCommand($"setscenario {BrokenScenario}");
        await LoadLobbyMaps();
        await Pair.WaitCommand($"setscenario {Scenario}");

        await Pair.WaitCommand("startround");
        Assert.That(_ticker.RunLevel, Is.EqualTo(GameRunLevel.PreRoundLobby));

        await Pair.WaitCommand("startround");
        AssertRound(Scenario, ScenarioMapPool, ScenarioPreset);
    }

    [Test]
    public async Task LobbyShowsOnlySpecialScenario()
    {
        var label = ((LobbyState) _clientState.CurrentState).Lobby!.FindControl<Label>("ScenarioLabel");
        Assert.That(label.Visible, Is.False);

        await Pair.WaitCommand($"setscenario {Scenario}");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(label.Visible, Is.True);
            Assert.That(label.Text, Does.Contain(_clientLoc.GetString(ScenarioName)));
        }

        await Pair.WaitCommand($"setscenario {Ordinary}");
        Assert.That(label.Visible, Is.False);
    }

    [Test]
    public async Task VoteChoosesScenarioThenItsMapAndPreset()
    {
        await Server.WaitAssertion(() =>
        {
            _roundEndVote.StartRoundEndVotes();

            var vote = GetVote(ScenarioVote);
            var options = vote.VotesPerOption.Keys.ToArray();
            using (Assert.EnterMultipleScope())
            {
                Assert.That(_vote.ActiveVotes.Count(), Is.EqualTo(1));
                Assert.That(options, Does.Contain(Ordinary));
                Assert.That(options, Does.Contain(Scenario));
                Assert.That(options, Does.Not.Contain(CrowdScenario));
            }

            CastVote(vote, Scenario);
        });
        await RunTicksSync(1);

        await Server.WaitAssertion(() =>
        {
            using (Assert.EnterMultipleScope())
            {
                Assert.That(GetMapOptions(), Is.EquivalentTo(new[] { ScenarioMap, SoloMap }));
                Assert.That(GetPresetOptions(), Is.EquivalentTo(new[] { ScenarioPreset, ScenarioVotePreset }));
            }

            CastVote(GetVote(MapVote), SProtoMan.Index<GameMapPrototype>(SoloMap));
            CastVote(GetVote(PresetVote), ScenarioVotePreset);
        });
        await RunTicksSync(1);

        await Pair.WaitCommand("startround");
        AssertRound(Scenario, SoloMapPool, ScenarioVotePreset);

        // Итоги голосования действуют один раунд.
        await Pair.WaitCommand("golobby");
        await Pair.WaitCommand("startround");
        AssertRound(Ordinary, OrdinaryMapPool, OrdinaryPreset);
    }

    [Test]
    public async Task ScenarioWithSingleMapSkipsMapVote()
    {
        await Server.WaitAssertion(() =>
        {
            Server.CfgMan.SetCVar(SunriseCCVars.GamePresetPool, ScenarioPresetPool);
            Assert.That(_scenario.TrySelect(SoloScenario, 1, out var reason), Is.True, reason);

            _roundEndVote.StartRoundEndVotes();

            using (Assert.EnterMultipleScope())
            {
                Assert.That(HasVote(MapVote), Is.False);
                Assert.That(HasVote(PresetVote), Is.True);
            }
        });
    }

    [Test]
    public async Task VoteWithoutVotesKeepsCurrentScenario()
    {
        await Server.WaitPost(() => _roundEndVote.StartRoundEndVotes());
        await RunTicksSync(1);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(_scenario.HasChoice, Is.True);
            Assert.That(_scenario.Selected.Id, Is.EqualTo(Ordinary));
        }
    }

    [Test]
    public async Task AdminChoiceBeatsRunningVote()
    {
        await Server.WaitAssertion(() =>
        {
            _roundEndVote.StartRoundEndVotes();
            CastVote(GetVote(ScenarioVote), Ordinary);
            Assert.That(_scenario.TrySelect(Scenario, 1, out var reason), Is.True, reason);
        });
        await RunTicksSync(1);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(_scenario.Selected.Id, Is.EqualTo(Scenario));
            Assert.That(GetPresetOptions(), Is.EquivalentTo(new[] { ScenarioPreset, ScenarioVotePreset }));
        }
    }

    [Test]
    public async Task AdminChoiceBeatsRunningMapVote()
    {
        await Server.WaitAssertion(() =>
        {
            Assert.That(_scenario.TrySelect(Ordinary, 1, out var reason), Is.True, reason);
            _roundEndVote.StartRoundEndVotes();
            CastVote(GetVote(MapVote), SProtoMan.Index<GameMapPrototype>(OrdinaryMap));

            Assert.That(_scenario.TrySelect(Scenario, 1, out reason), Is.True, reason);
        });
        await RunTicksSync(1);

        await Pair.WaitCommand("startround");
        AssertRound(Scenario, ScenarioMapPool, ScenarioPreset);
    }

    [Test]
    public async Task CancelledVoteContinuesWithOrdinaryVotes()
    {
        await Server.WaitAssertion(() =>
        {
            _roundEndVote.StartRoundEndVotes();

            var vote = GetVote(ScenarioVote);
            CastVote(vote, Scenario);
            vote.Cancel();

            using (Assert.EnterMultipleScope())
            {
                Assert.That(_scenario.HasChoice, Is.False);
                Assert.That(GetMapOptions(), Is.EquivalentTo(new[] { OrdinaryMap }));
            }
        });
    }

    [Test]
    public async Task CancelledVoteResumesLobby()
    {
        await Server.WaitAssertion(() =>
        {
            Server.CfgMan.SetCVar(SunriseCCVars.RunMapVoteAfterRestart, false);
            Server.CfgMan.SetCVar(SunriseCCVars.RunPresetVoteAfterRestart, false);

            _roundEndVote.StartRoundEndVotes();
            Assert.That(_ticker.Paused, Is.True);

            GetVote(ScenarioVote).Cancel();
            Assert.That(_ticker.Paused, Is.False);

            _vote.CreateStandardVote(null, StandardVoteType.Map);
            Assert.That(_ticker.Paused, Is.True);

            GetVote(MapVote).Cancel();
            Assert.That(_ticker.Paused, Is.False);
        });
    }

    [Test]
    public async Task VoteFinishedAfterRoundStartIsIgnored()
    {
        await Server.WaitAssertion(() =>
        {
            _roundEndVote.StartRoundEndVotes();
            CastVote(GetVote(ScenarioVote), Scenario);
            _ticker.StartRound();
        });
        await RunTicksSync(1);

        AssertRound(Ordinary, OrdinaryMapPool, OrdinaryPreset);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(_scenario.HasChoice, Is.False);
            Assert.That(_vote.ActiveVotes, Is.Empty);
        }
    }

    private static string GetMapYaml(string id, int minPlayers, int maxPlayers)
    {
        return $@"
- type: gameMap
  id: {id}
  mapName: {id}
  mapPath: /Maps/Test/empty.yml
  minPlayers: {minPlayers}
  maxPlayers: {maxPlayers}
  stations:
    Empty:
      stationProto: StandardNanotrasenStation
      components:
        - type: StationNameSetup
          mapNameTemplate: ""Empty""
        - type: StationJobs
          availableJobs:
            Passenger: [ -1, -1 ]
";
    }

    /// <summary>
    /// Переводит часы лобби так, чтобы сервер загрузил карты, но раунд ещё не начался.
    /// </summary>
    private async Task LoadLobbyMaps()
    {
        await Server.WaitPost(() => _ticker.DelayStart(_ticker.RoundPreloadTime / 2 - _ticker.LobbyDuration));
        await RunTicksSync(1);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(_scenario.Active, Is.Not.Null);
            Assert.That(_ticker.RunLevel, Is.EqualTo(GameRunLevel.PreRoundLobby));
        }
    }

    private void AssertRound(string scenario, string mapPool, string preset)
    {
        var maps = SProtoMan.Index<GameMapPoolPrototype>(mapPool).Maps.Select(map => map.Id);
        var rules = _ticker.GetActiveGameRules()
            .Count(rule => SEntMan.GetComponent<MetaDataComponent>(rule).EntityPrototype?.ID == ScenarioRule);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(_ticker.RunLevel, Is.EqualTo(GameRunLevel.InRound));
            Assert.That(_scenario.Active?.Id, Is.EqualTo(scenario));
            Assert.That(maps, Does.Contain(_gameMap.GetSelectedMap()!.ID));
            Assert.That(_ticker.CurrentPreset?.ID, Is.EqualTo(preset));
            Assert.That(rules, Is.EqualTo(scenario == Ordinary ? 0 : 1));
        }
    }

    private IVoteHandle GetVote(string title)
    {
        return _vote.ActiveVotes.Single(vote => vote.Title == _loc.GetString(title));
    }

    private bool HasVote(string title)
    {
        return _vote.ActiveVotes.Any(vote => vote.Title == _loc.GetString(title));
    }

    private string[] GetMapOptions()
    {
        // Карта из варианта «секретная» есть и среди остальных.
        return GetVote(MapVote).VotesPerOption.Keys
            .Cast<GameMapPrototype>()
            .Select(map => map.ID)
            .Distinct()
            .ToArray();
    }

    private string[] GetPresetOptions()
    {
        return GetVote(PresetVote).VotesPerOption.Keys.Cast<string>().ToArray();
    }

    private void CastVote(IVoteHandle vote, object option)
    {
        vote.CastVote(ServerSession!, vote.VotesPerOption.Keys.ToList().IndexOf(option));
    }
}
