using Content.Server.Bed.Cryostorage;
using Content.Server.GameTicking;
using Content.Shared._Sunrise.Tutorial.Components;
using Content.Shared._Sunrise.SunriseCCVars;
using Content.Shared.GameTicking;
using Content.Shared.Ghost.Components;
using Content.Shared.Mind.Components;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Players.PlayTimeTracking;
using Content.Shared.Preferences;
using Content.Shared.Roles;
using Prometheus;
using Robust.Shared.Enums;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Server._Sunrise.GameplayMetrics;

/// <summary>
/// Метрики удержания: на каком этапе и по какой причине уходят игроки и как проходят первый день новые игроки.
/// </summary>
public sealed partial class MetricsSystem
{
    private static readonly TimeSpan FirstDayDuration = TimeSpan.FromDays(1);
    private static readonly TimeSpan FunnelEntryLifetime = TimeSpan.FromDays(2);

    // Явные границы, чтобы в Grafana можно было писать le="300" вместо подбора регулярок.
    private static readonly double[] DurationBuckets =
        [60, 120, 300, 600, 900, 1200, 1800, 2700, 3600, 5400, 7200, 10800, 14400];

    private static readonly double[] ShortDurationBuckets =
        [10, 30, 60, 120, 300, 600, 900, 1800, 3600];

    private static readonly Counter PlayerLeaveTotal = Metrics.CreateCounter(
        "ss14_player_leave_total",
        "Player disconnects by game stage, disconnect cause and player type.",
        new CounterConfiguration { LabelNames = ["stage", "cause", "player_type"] });

    private static readonly Histogram PlayerConnectionDurationSeconds = Metrics.CreateHistogram(
        "ss14_player_connection_duration_seconds",
        "Real time between connecting to the server and disconnecting.",
        new HistogramConfiguration { LabelNames = ["player_type"], Buckets = DurationBuckets });

    private static readonly Histogram PlayerJoiningBeforeLeaveSeconds = Metrics.CreateHistogram(
        "ss14_player_joining_before_leave_seconds",
        "Time spent connecting (queue, registration, loading) by players who left before reaching the lobby.",
        new HistogramConfiguration { LabelNames = ["player_type"], Buckets = ShortDurationBuckets });

    private static readonly Histogram PlayerLobbyWaitBeforeLeaveSeconds = Metrics.CreateHistogram(
        "ss14_player_lobby_wait_before_leave_seconds",
        "Time spent in the lobby by players who disconnected from the lobby.",
        new HistogramConfiguration { LabelNames = ["player_type"], Buckets = DurationBuckets });

    private static readonly Histogram PlayerLeaveAfterDeathSeconds = Metrics.CreateHistogram(
        "ss14_player_leave_after_death_seconds",
        "Time between the player's last death in the round and their disconnect.",
        new HistogramConfiguration { LabelNames = ["player_type"], Buckets = ShortDurationBuckets });

    private static readonly Histogram PlayerRoundTimeSeconds = Metrics.CreateHistogram(
        "ss14_player_round_time_seconds",
        "Time from spawning into the round until leaving it or the round ending.",
        new HistogramConfiguration { LabelNames = ["role", "is_antag", "outcome"], Buckets = DurationBuckets });

    private static readonly Histogram PlayerRoundTimeByTypeSeconds = Metrics.CreateHistogram(
        "ss14_player_round_time_by_type_seconds",
        "Time from spawning into the round until leaving it or the round ending, by player type.",
        new HistogramConfiguration { LabelNames = ["player_type", "outcome"], Buckets = DurationBuckets });

    private static readonly Counter PlayerRoundSpawnTotal = Metrics.CreateCounter(
        "ss14_player_round_spawn_total",
        "Player spawns into a round by gamemode, job preference fit and player type.",
        new CounterConfiguration { LabelNames = ["gamemode", "assignment", "player_type"] });

    private static readonly Counter PlayerRoundLeaveTotal = Metrics.CreateCounter(
        "ss14_player_round_leave_total",
        "Spawned players that disconnected and did not come back before the round ended, by gamemode, job preference fit and player type.",
        new CounterConfiguration { LabelNames = ["gamemode", "assignment", "player_type"] });

    private static readonly Counter RoundEndPlayersTotal = Metrics.CreateCounter(
        "ss14_round_end_players_total",
        "Non-observer players in the round end summary by their final state.",
        new CounterConfiguration { LabelNames = ["state"] });

    private static readonly Counter NewPlayerFunnelTotal = Metrics.CreateCounter(
        "ss14_new_player_funnel_total",
        "Players on their first day on the server that reached each onboarding step, by account age.",
        new CounterConfiguration { LabelNames = ["step", "account"] });

    private const string StageJoining = "joining";
    private const string StageLobby = "lobby";
    private const string StageAlive = "alive";
    private const string StageCrit = "crit";
    private const string StageDead = "dead";
    private const string StageGhost = "ghost";
    private const string StagePostRound = "postround";
    private const string StageTutorial = "tutorial";

    private const string CauseQuit = "quit";
    private const string CauseTimeout = "timeout";
    private const string CauseAfk = "afk";
    private const string CauseRestart = "restart";
    private const string CauseOther = "other";

    private const string PlayerTypeNewAccount = "new_account";
    private const string PlayerTypeNewPlayer = "new_player";
    private const string PlayerTypeNewbie = "newbie";
    private const string PlayerTypeRegular = "regular";
    private const string PlayerTypeUnknown = "unknown";

    private const string OutcomeLeft = "left";
    private const string OutcomeRoundEnd = "round_end";
    private const string OutcomeRespawn = "respawn";
    private const string OutcomeCryo = "cryo";

    private readonly Dictionary<NetUserId, PlayerRetentionState> _retention = new();
    private readonly Dictionary<NetUserId, NewPlayerFunnelProgress> _newPlayerFunnel = new();
    private readonly Dictionary<NetUserId, PendingLeave> _pendingLeaves = new();
    private readonly Dictionary<NetUserId, string> _pendingLeaveCauses = new();
    private readonly Dictionary<NetUserId, LeftRound> _leftRounds = new();

    private TimeSpan _newAccountThreshold;
    private TimeSpan _newbiePlaytime;
    private string _afkKickReason = string.Empty;

    private void InitializeRetention()
    {
        _player.PlayerStatusChanged += OnPlayerStatusChanged;
        _net.Disconnect += OnNetDisconnect;

        Subs.CVar(_cfg, SunriseCCVars.MetricsNewAccountThreshold, value => _newAccountThreshold = value, true);
        Subs.CVar(_cfg, SunriseCCVars.MetricsNewbiePlaytime, value => _newbiePlaytime = value, true);

        _afkKickReason = Loc.GetString("afk-system-kick-reason");
    }

    private void ShutdownRetention()
    {
        _player.PlayerStatusChanged -= OnPlayerStatusChanged;
        _net.Disconnect -= OnNetDisconnect;

        _retention.Clear();
        _newPlayerFunnel.Clear();
        _pendingLeaves.Clear();
        _pendingLeaveCauses.Clear();
        _leftRounds.Clear();
    }

    private void OnPlayerStatusChanged(object? sender, SessionStatusEventArgs args)
    {
        switch (args.NewStatus)
        {
            case SessionStatus.Connected:
                OnPlayerConnected(args.Session);
                break;

            case SessionStatus.InGame:
                OnPlayerInGame(args.Session);
                break;

            case SessionStatus.Disconnected:
                OnPlayerDisconnected(args.Session);
                break;
        }
    }

    private void OnPlayerConnected(ICommonSession session)
    {
        var userId = session.UserId;

        // Уход без события сети не должен потеряться и не должен получить чужую причину.
        if (_pendingLeaves.Remove(userId, out var staleLeave))
            PlayerLeaveTotal.WithLabels(staleLeave.Stage, CauseOther, staleLeave.PlayerType).Inc();

        _pendingLeaveCauses.Remove(userId);

        var state = new PlayerRetentionState { ConnectedAt = _gameTiming.RealTime };
        _retention[userId] = state;

        // Без Prometheus запрос не нужен; заодно не создаётся запись воронки, и шаги не пишутся в базу.
        if (_metricsEnabled)
            LoadFirstSeenTime(session, state);
    }

    private async void LoadFirstSeenTime(ICommonSession session, PlayerRetentionState state)
    {
        DateTime? firstSeen = null;

        try
        {
            var record = await _db.GetPlayerRecordByUserId(session.UserId);
            firstSeen = record?.FirstSeenTime.UtcDateTime;
        }
        catch (Exception e)
        {
            Log.Warning($"Failed to load first seen time of {session} for retention metrics: {e}");
        }

        // Пока шёл запрос, игрок мог отключиться и переподключиться.
        if (!_retention.TryGetValue(session.UserId, out var current) || current != state)
            return;

        state.FirstSeenTime = firstSeen;
        state.FirstSeenLoaded = true;

        if (firstSeen is not { } firstSeenTime || DateTime.UtcNow - firstSeenTime >= FirstDayDuration)
            return;

        if (!_newPlayerFunnel.ContainsKey(session.UserId))
        {
            _newPlayerFunnel[session.UserId] = new NewPlayerFunnelProgress
            {
                FirstSeenTime = firstSeenTime,
                Account = GetAccountLabel(session),
            };
        }

        // Шаги, пройденные до ответа базы, засчитываем задним числом с исходным временем.
        var utcNow = DateTime.UtcNow;
        var realNow = _gameTiming.RealTime;
        AdvanceFunnel(session.UserId, NewPlayerFunnelStep.Connected, utcNow - (realNow - state.ConnectedAt));

        if (state.ReachedLobby)
        {
            var lobbyAt = state.LobbyEnteredAt is { } lobbyEnteredAt ? utcNow - (realNow - lobbyEnteredAt) : utcNow;
            AdvanceFunnel(session.UserId, NewPlayerFunnelStep.Lobby, lobbyAt);
        }

        if (state.Round is { } round)
            AdvanceFunnel(session.UserId, NewPlayerFunnelStep.Spawned, utcNow - (_gameTiming.CurTime - round.SpawnedAt));
    }

    private void OnPlayerDisconnected(ICommonSession session)
    {
        var userId = session.UserId;
        if (!_retention.Remove(userId, out var state))
            return;

        var stage = GetLeaveStage(session, state);
        var playerType = GetPlayerType(session, state);
        var now = _gameTiming.RealTime;

        PlayerConnectionDurationSeconds.WithLabels(playerType).Observe((now - state.ConnectedAt).TotalSeconds);

        switch (stage)
        {
            case StageJoining:
                PlayerJoiningBeforeLeaveSeconds.WithLabels(playerType).Observe((now - state.ConnectedAt).TotalSeconds);
                break;

            case StageLobby when state.LobbyEnteredAt is { } lobbyEnteredAt:
                PlayerLobbyWaitBeforeLeaveSeconds.WithLabels(playerType).Observe((now - lobbyEnteredAt).TotalSeconds);
                break;

            case StageDead or StageGhost when state.LastDeathAt is { } lastDeathAt:
                PlayerLeaveAfterDeathSeconds.WithLabels(playerType)
                    .Observe((_gameTiming.CurTime - lastDeathAt).TotalSeconds);
                break;
        }

        // Участие откладывается до конца раунда: игрок может переподключиться и продолжить его.
        if (state.Round is { } round)
        {
            // Прежнее отложенное участие закрываем, чтобы новое его не затёрло.
            if (_leftRounds.Remove(userId, out var previous))
                FinishLeftRound(userId, previous);

            _leftRounds[userId] = new LeftRound(round, _gameTiming.CurTime, state.HasDiedThisRound, state.LastDeathAt);
        }

        // Причина приходит отдельным событием сети, порядок которого не гарантирован.
        if (_pendingLeaveCauses.Remove(userId, out var cause))
        {
            PlayerLeaveTotal.WithLabels(stage, cause, playerType).Inc();
            return;
        }

        _pendingLeaves[userId] = new PendingLeave(stage, playerType);
    }

    private void OnPlayerInGame(ICommonSession session)
    {
        var userId = session.UserId;

        if (!_leftRounds.Remove(userId, out var left))
            return;

        // Разум мог быть стёрт, например респавном администратора, пока игрок был отключён.
        // Тогда GameTicker отправит игрока в лобби, а участие сразу закрывается как покинутое.
        if (!_retention.TryGetValue(userId, out var state) || !_minds.TryGetMind(userId, out _))
        {
            FinishLeftRound(userId, left);
            return;
        }

        // Переподключение в тот же раунд продолжает прежнее участие, спавн повторно не считается.
        state.ReachedLobby = true;
        state.Round = left.Round;
        state.HasDiedThisRound = left.HasDiedThisRound;
        state.LastDeathAt = left.LastDeathAt;
    }

    private void OnNetDisconnect(object? sender, NetDisconnectedArgs args)
    {
        var userId = args.Channel.UserId;
        var cause = GetLeaveCause(args);

        if (_pendingLeaves.Remove(userId, out var pending))
        {
            PlayerLeaveTotal.WithLabels(pending.Stage, cause, pending.PlayerType).Inc();
            return;
        }

        // Сохраняем причину, только если смена статуса сессии ещё впереди.
        if (_retention.ContainsKey(userId))
            _pendingLeaveCauses[userId] = cause;
    }

    [SubscribeLocalEvent]
    private void OnPlayerJoinedLobby(PlayerJoinedLobbyEvent ev)
    {
        if (!_retention.TryGetValue(ev.PlayerSession.UserId, out var state))
            return;

        // Респавн посреди раунда возвращает игрока в лобби, и участие в раунде заканчивается.
        // При рестарте раунда уровень уже PreRoundLobby, такое участие закроет очистка раунда.
        if (state.Round is { } round && _gameTicker.RunLevel == GameRunLevel.InRound)
        {
            FinishRoundParticipation(ev.PlayerSession.UserId, round, OutcomeRespawn, _gameTiming.CurTime);
            state.Round = null;
        }

        state.ReachedLobby = true;
        state.LobbyEnteredAt = _gameTiming.RealTime;

        // Кешируем тип игрока, пока данные о наигранном времени точно загружены.
        GetPlayerType(ev.PlayerSession, state);
        AdvanceFunnel(ev.PlayerSession.UserId, NewPlayerFunnelStep.Lobby);
    }

    [SubscribeLocalEvent]
    private void OnPlayerSpawnComplete(PlayerSpawnCompleteEvent ev)
    {
        var userId = ev.Player.UserId;
        if (!_retention.TryGetValue(userId, out var state))
            return;

        state.ReachedLobby = true;

        if (state.Round == null)
        {
            var round = new RoundParticipation
            {
                SpawnedAt = _gameTiming.CurTime,
                Body = ev.Mob,
                Role = ev.JobId ?? "unknown",
                Assignment = GetAssignmentLabel(ev),
                PlayerType = GetPlayerType(ev.Player, state),
                Gamemode = GetGamemodeLabel(),
            };

            state.Round = round;
            PlayerRoundSpawnTotal.WithLabels(round.Gamemode, round.Assignment, round.PlayerType).Inc();
        }

        AdvanceFunnel(userId, NewPlayerFunnelStep.Spawned);
    }

    [SubscribeLocalEvent]
    private void OnCryostorageEntered(EntityUid uid, MindContainerComponent comp, CryostorageEnteredEvent args)
    {
        // Пара CryostorageContainedComponent + событие уже занята StorytellerHistorySystem,
        // а контейнер разума есть у любого тела игрока.
        // К этому моменту игрок уже мог стать призраком, поэтому участие ищем по телу со спавна.
        foreach (var (userId, state) in _retention)
        {
            if (state.Round is not { } round || round.Body != uid)
                continue;

            FinishRoundParticipation(userId, round, OutcomeCryo, _gameTiming.CurTime);
            state.Round = null;
            return;
        }

        // Разум остался в теле, только если крио разрешает вернуться в него (game.cryo_sleep_rejoining).
        // HasMind не годится: у возвратного призрака разум числится за телом, хотя сам игрок в призраке.
        if (_minds.TryGetMind(uid, out _, out var mind, comp) && mind.CurrentEntity == uid)
            return;

        // Тело отключившегося игрока ушло в крио: причина ухода — отключение, поэтому исход остаётся left.
        // Закрываем сразу, чтобы переподключение призраком не продолжило участие до конца раунда.
        foreach (var (userId, left) in _leftRounds)
        {
            if (left.Round.Body != uid)
                continue;

            _leftRounds.Remove(userId);
            FinishLeftRound(userId, left);
            return;
        }
    }

    private void RecordRoundEndRetention(RoundEndMessageEvent ev)
    {
        foreach (var info in ev.AllPlayersEndInfo)
        {
            if (info.Observer)
                continue;

            RoundEndPlayersTotal.WithLabels(GetRoundEndStateLabel(info)).Inc();
        }

        var now = _gameTiming.CurTime;
        foreach (var (userId, state) in _retention)
        {
            if (state.Round is not { } round)
                continue;

            FinishRoundParticipation(userId, round, OutcomeRoundEnd, now);
            state.Round = null;
            AdvanceFunnel(userId, NewPlayerFunnelStep.RoundCompleted);
        }

        FinishLeftRounds();
    }

    /// <summary>
    /// Закрывает участия игроков, которые отключились и так и не вернулись до конца раунда.
    /// </summary>
    private void FinishLeftRounds()
    {
        foreach (var (userId, left) in _leftRounds)
        {
            FinishLeftRound(userId, left);
        }

        _leftRounds.Clear();
    }

    private void FinishLeftRound(NetUserId userId, LeftRound left)
    {
        // Тип игрока берём на момент спавна, чтобы уход попал в ту же группу, что и спавн.
        var round = left.Round;
        PlayerRoundLeaveTotal.WithLabels(round.Gamemode, round.Assignment, round.PlayerType).Inc();
        FinishRoundParticipation(userId, round, OutcomeLeft, left.LeftAt);
    }

    [SubscribeLocalEvent]
    private void OnRoundRestartCleanup(RoundRestartCleanupEvent ev)
    {
        var now = _gameTiming.RealTime;
        var curTime = _gameTiming.CurTime;

        foreach (var (userId, state) in _retention)
        {
            // Раунд мог быть перезапущен без штатного завершения.
            if (state.Round is { } round)
            {
                FinishRoundParticipation(userId, round, OutcomeRoundEnd, curTime);
                state.Round = null;
            }

            state.HasDiedThisRound = false;
            state.LastDeathAt = null;

            if (state.ReachedLobby)
                state.LobbyEnteredAt = now;
        }

        FinishLeftRounds();

        var utcNow = DateTime.UtcNow;
        var expired = new List<NetUserId>();
        foreach (var (userId, progress) in _newPlayerFunnel)
        {
            if (utcNow - progress.FirstSeenTime > FunnelEntryLifetime)
                expired.Add(userId);
        }

        foreach (var userId in expired)
        {
            _newPlayerFunnel.Remove(userId);
        }
    }

    /// <summary>
    /// Записывает метрики завершённого участия. Сбросить ссылку на участие в состоянии игрока должен вызывающий.
    /// </summary>
    private void FinishRoundParticipation(NetUserId userId, RoundParticipation round, string outcome, TimeSpan endedAt)
    {
        var isAntag = _minds.TryGetMind(userId, out var mind) && _roles.MindIsAntagonist(mind.Value.Owner)
            ? "true"
            : "false";

        var seconds = (endedAt - round.SpawnedAt).TotalSeconds;
        PlayerRoundTimeSeconds.WithLabels(round.Role, isAntag, outcome).Observe(seconds);
        PlayerRoundTimeByTypeSeconds.WithLabels(round.PlayerType, outcome).Observe(seconds);
        PlayerDeathsPerRound.WithLabels(round.Role).Observe(round.Deaths);
    }

    /// <summary>
    /// Засчитывает шаг воронки нового игрока.
    /// </summary>
    /// <param name="reachedAt">UTC-время, когда игрок достиг шага; по умолчанию — текущее.</param>
    private void AdvanceFunnel(NetUserId userId, NewPlayerFunnelStep step, DateTime? reachedAt = null)
    {
        // Флаги в памяти лишь экономят запросы, источник истины — таблица шагов в базе.
        if (!_newPlayerFunnel.TryGetValue(userId, out var progress) || (progress.Reached & step) != 0)
            return;

        // Запись живёт дольше суток ради очистки, но шаги после первых суток в воронку не идут.
        var time = reachedAt ?? DateTime.UtcNow;
        if (time - progress.FirstSeenTime >= FirstDayDuration)
            return;

        progress.Reached |= step;
        RecordFunnelStep(userId, GetFunnelStepLabel(step), progress.Account, time);
    }

    private async void RecordFunnelStep(NetUserId userId, string step, string account, DateTime reachedAt)
    {
        try
        {
            var server = await _dbEntry.ServerEntity;

            // Шаг уже был засчитан до перезапуска процесса сервера.
            if (!await _db.TryAddNewPlayerOnboardingStepAsync(userId.UserId, server.Id, step, reachedAt))
                return;

            NewPlayerFunnelTotal.WithLabels(step, account).Inc();
        }
        catch (Exception e)
        {
            Log.Warning($"Failed to record new player funnel step {step} for {userId}: {e}");
        }
    }

    private string GetLeaveStage(ICommonSession session, PlayerRetentionState state)
    {
        if (!_gameTicker.UserHasJoinedGame(session.UserId))
            return state.ReachedLobby ? StageLobby : StageJoining;

        var entity = _minds.TryGetMind(session.UserId, out var mind) ? mind.Value.Comp.CurrentEntity : null;

        if (HasComp<TutorialPlayerComponent>(entity))
            return StageTutorial;

        if (_gameTicker.RunLevel == GameRunLevel.PostRound)
            return StagePostRound;

        if (entity == null || HasComp<GhostComponent>(entity))
            return StageGhost;

        if (!TryComp<MobStateComponent>(entity, out var mobState))
            return StageAlive;

        return mobState.CurrentState switch
        {
            MobState.Critical => StageCrit,
            MobState.Dead => StageDead,
            _ => StageAlive,
        };
    }

    private string GetLeaveCause(NetDisconnectedArgs args)
    {
        if (args.Message.RedialFlag)
            return CauseRestart;

        var reason = args.Reason;

        // Строки клиента: закрытие игры и кнопка «Отключиться» в меню.
        if (reason.Contains("Client shutting down", StringComparison.Ordinal) ||
            reason.Contains("Disconnect command used", StringComparison.Ordinal))
            return CauseQuit;

        if (reason.Contains("timed out", StringComparison.OrdinalIgnoreCase))
            return CauseTimeout;

        if (_afkKickReason.Length > 0 && reason.Contains(_afkKickReason, StringComparison.Ordinal))
            return CauseAfk;

        return CauseOther;
    }

    private string GetPlayerType(ICommonSession session, PlayerRetentionState state)
    {
        var isNewAccount = IsNewAccount(session);

        if (state.FirstSeenTime is { } firstSeen && DateTime.UtcNow - firstSeen < FirstDayDuration)
            return isNewAccount ? PlayerTypeNewAccount : PlayerTypeNewPlayer;

        // Данные базы ещё не пришли, но свежий аккаунт однозначно новый игрок.
        if (!state.FirstSeenLoaded && isNewAccount)
            return PlayerTypeNewAccount;

        if (_playTime.TryGetTrackerTimes(session, out var trackers))
        {
            // Новичок без наигранного времени ещё не имеет записи общего трекера.
            trackers.TryGetValue(PlayTimeTrackingShared.TrackerOverall.Id, out var overall);
            state.CachedPlayerType = overall < _newbiePlaytime ? PlayerTypeNewbie : PlayerTypeRegular;
        }

        return state.CachedPlayerType ?? PlayerTypeUnknown;
    }

    private bool IsNewAccount(ICommonSession session)
    {
        return _accountCreation.TryGetAccountAge(session, out var age) && age <= _newAccountThreshold;
    }

    private string GetAccountLabel(ICommonSession session)
    {
        if (!_accountCreation.TryGetAccountAge(session, out var age))
            return "unknown";

        return age <= _newAccountThreshold ? "new" : "old";
    }

    private static string GetAssignmentLabel(PlayerSpawnCompleteEvent ev)
    {
        if (ev.LateJoin)
            return "late_join";

        if (ev.JobId == null)
            return "none";

        if (!ev.Profile.JobPriorities.TryGetValue(new ProtoId<JobPrototype>(ev.JobId), out var priority))
            return "unwanted";

        return priority == JobPriority.Never ? "unwanted" : GetPriorityLabel(priority);
    }

    private string GetRoundEndStateLabel(RoundEndMessageEvent.RoundEndPlayerInfo info)
    {
        if (!info.Connected)
            return "disconnected";

        // PlayerNetEntity — первое тело игрока, поэтому сначала смотрим текущую сущность его разума.
        EntityUid? current = null;
        if (info.PlayerGuid is { } userId && _minds.TryGetMind(userId, out var mind))
            current = mind.Value.Comp.CurrentEntity;

        if (current == null && TryGetEntity(info.PlayerNetEntity, out var original))
            current = original;

        if (current is not { } entity)
            return "unknown";

        if (HasComp<GhostComponent>(entity))
            return StageGhost;

        if (!TryComp<MobStateComponent>(entity, out var mobState))
            return "unknown";

        return mobState.CurrentState switch
        {
            MobState.Alive => StageAlive,
            MobState.Critical => StageCrit,
            MobState.Dead => StageDead,
            _ => "unknown",
        };
    }

    private static string GetFunnelStepLabel(NewPlayerFunnelStep step)
    {
        return step switch
        {
            NewPlayerFunnelStep.Connected => "connected",
            NewPlayerFunnelStep.Lobby => "lobby",
            NewPlayerFunnelStep.Spawned => "spawned",
            NewPlayerFunnelStep.RoundCompleted => "round_completed",
            _ => "unknown",
        };
    }

    /// <summary>
    /// Состояние подключённого игрока, нужное для метрик удержания.
    /// </summary>
    private sealed class PlayerRetentionState
    {
        public TimeSpan ConnectedAt;
        public TimeSpan? LobbyEnteredAt;
        public bool ReachedLobby;

        public DateTime? FirstSeenTime;
        public bool FirstSeenLoaded;
        public string? CachedPlayerType;

        public RoundParticipation? Round;
        public bool HasDiedThisRound;
        public TimeSpan? LastDeathAt;
    }

    /// <summary>
    /// Участие игрока в текущем раунде с момента спавна.
    /// </summary>
    private sealed class RoundParticipation
    {
        public TimeSpan SpawnedAt;
        public EntityUid Body;
        public string Role = "unknown";
        public string Assignment = "none";
        public string PlayerType = PlayerTypeUnknown;
        public string Gamemode = "unknown";
        public int Deaths;
    }

    /// <summary>
    /// Прогресс нового игрока по шагам первого дня.
    /// </summary>
    private sealed class NewPlayerFunnelProgress
    {
        public DateTime FirstSeenTime;
        public string Account = "unknown";
        public NewPlayerFunnelStep Reached;
    }

    [Flags]
    private enum NewPlayerFunnelStep : byte
    {
        None = 0,
        Connected = 1 << 0,
        Lobby = 1 << 1,
        Spawned = 1 << 2,
        RoundCompleted = 1 << 3,
    }

    private readonly record struct PendingLeave(string Stage, string PlayerType);

    /// <summary>
    /// Участие отключившегося игрока, которое продолжится, если он вернётся до конца раунда.
    /// </summary>
    private readonly record struct LeftRound(
        RoundParticipation Round,
        TimeSpan LeftAt,
        bool HasDiedThisRound,
        TimeSpan? LastDeathAt);
}
