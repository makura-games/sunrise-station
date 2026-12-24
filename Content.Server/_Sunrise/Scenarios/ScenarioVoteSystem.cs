using Content.Server.Administration.Logs;
using Content.Server.Chat.Managers;
using Content.Server.GameTicking;
using Content.Server.Maps;
using Content.Server.Voting;
using Content.Server.Voting.Managers;
using Content.Shared._Sunrise.Scenarios;
using Content.Shared._Sunrise.SunriseCCVars;
using Content.Shared.Database;
using Robust.Server.Player;
using Robust.Shared.Configuration;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Server._Sunrise.Scenarios;

/// <summary>
/// Проводит в лобби голосование за сценарий. От его итога зависят карты и режимы следующих голосований.
/// </summary>
public sealed partial class ScenarioVoteSystem : EntitySystem
{
    [Dependency] private IAdminLogManager _adminLogger = default!;
    [Dependency] private IChatManager _chat = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameMapManager _gameMap = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private IVoteManager _vote = default!;
    [Dependency] private GameTicker _ticker = default!;
    [Dependency] private ScenarioSystem _scenario = default!;

    /// <summary>
    /// Начинает голосование, если сценарий ещё не выбран и вариантов больше одного.
    /// </summary>
    /// <param name="onCompleted">
    /// Вызывается после итога или отмены, пока карты раунда не загружены. Если голосование не началось, не вызывается.
    /// </param>
    public bool TryStartVote(Action onCompleted)
    {
        if (!CanStartVote())
            return false;

        var scenarios = _scenario.GetVoteOptions();
        if (scenarios.Count < 2)
            return false;

        StartVote(scenarios, onCompleted);
        return true;
    }

    private bool CanStartVote()
    {
        return _cfg.GetCVar(SunriseCCVars.ScenarioEnabled) &&
               _cfg.GetCVar(SunriseCCVars.ScenarioVoteEnabled) &&
               _player.PlayerCount > 0 &&
               _scenario.Active == null &&
               !_scenario.HasChoice &&
               _gameMap.GetSelectedMap() == null;
    }

    private void StartVote(List<ScenarioPrototype> scenarios, Action onCompleted)
    {
        var options = new VoteOptions
        {
            Title = Loc.GetString("sunrise-scenario-vote-title"),
            Duration = TimeSpan.FromSeconds(_cfg.GetCVar(SunriseCCVars.ScenarioVoteDuration)),
            DisplayVotes = _cfg.GetCVar(SunriseCCVars.ShowPresetVotes),
        };
        options.SetInitiatorOrServer(null);

        foreach (var scenario in scenarios)
        {
            options.Options.Add((Loc.GetString(scenario.Name), scenario.ID));
        }

        var roundId = _ticker.RoundId;
        var vote = _vote.CreateVote(options);

        vote.OnFinished += (_, args) =>
        {
            if (!IsLobbyOpen(roundId))
                return;

            ApplyResult(args);
            onCompleted();
        };

        vote.OnCancelled += _ =>
        {
            if (IsLobbyOpen(roundId))
                onCompleted();
        };
    }

    /// <summary>
    /// Проверяет, что идёт то же лобби и карты раунда ещё не загружены.
    /// </summary>
    private bool IsLobbyOpen(int roundId)
    {
        return _ticker.RunLevel == GameRunLevel.PreRoundLobby && _ticker.RoundId == roundId && _scenario.Active == null;
    }

    private void ApplyResult(VoteFinishedEventArgs args)
    {
        if (_scenario.HasChoice)
        {
            _chat.DispatchServerAnnouncement(Loc.GetString("sunrise-scenario-vote-overridden",
                ("scenario", _scenario.GetName(_scenario.Selected))));
            return;
        }

        var picked = PickWinner(args);
        if (!_scenario.TrySelect(picked, 1, out var reason))
        {
            _chat.DispatchServerAnnouncement(reason);
            return;
        }

        _adminLogger.Add(LogType.Vote, LogImpact.Medium, $"Scenario vote finished: {picked.Id}");
        _chat.DispatchServerAnnouncement(Loc.GetString(
            args.Winner == null ? "sunrise-scenario-vote-tie" : "sunrise-scenario-vote-win",
            ("scenario", _scenario.GetName(picked))));
    }

    /// <summary>
    /// При равенстве голосов и без голосов оставляет текущий сценарий, если он среди победителей.
    /// </summary>
    private ProtoId<ScenarioPrototype> PickWinner(VoteFinishedEventArgs args)
    {
        if (args.Winner is string winner)
            return winner;

        if (args.Winners.Contains(_scenario.Selected.Id))
            return _scenario.Selected;

        return (string) _random.Pick(args.Winners);
    }
}
