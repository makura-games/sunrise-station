using System.Collections.Concurrent;
using System.Linq;
using System.Net.Http;
using System.Threading.Tasks;
using Content.Server.GameTicking;
using Content.Server.Players.PlayTimeTracking;
using Content.Shared._Sunrise.Surveys;
using Content.Shared.CCVar;
using Content.Shared.GameTicking;
using Content.Shared.Ghost.Components;
using Content.Shared.Players.PlayTimeTracking;
using Robust.Server.Player;
using Robust.Shared.Configuration;
using Robust.Shared.Player;
using Robust.Shared.Timing;
using Vars = Content.Shared._Sunrise.SunriseCCVars.SunriseCCVars;

namespace Content.Server._Sunrise.Surveys;

public sealed partial class SurveySystem : EntitySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private GameTicker _ticker = default!;
    [Dependency] private PlayTimeTrackingManager _playtime = default!;
    [Dependency] private IPlayerManager _players = default!;

    private readonly ConcurrentQueue<Action> _completions = new();
    private readonly Dictionary<Guid, Visit> _visits = new();
    private SurveyApiClient? _api;
    private SurveyCatalog? _catalog;
    private string _server = "";
    private TimeSpan _lastSuccess;
    private TimeSpan _nextRefresh;
    private TimeSpan _nextBatch;
    private bool _prefetch;
    private bool _refreshing;
    private int _failures;
    private int _catalogGeneration;
    // Загрузка состояний после раунда не должна занимать места у отправки ответов и подписей.
    private readonly RequestPool _loads = new();
    private readonly RequestPool _actions = new();
    // Подписи, подтверждённые во время обновления каталога: в ответе сайта их может ещё не быть.
    private readonly Dictionary<Guid, int> _newSignatures = new();
    private string[] _rejectedForms = [];
    public long HttpRequests => _api?.Requests ?? 0;

    private TimeSpan Now => _timing.RealTime;
    private int Capacity => Math.Clamp(_cfg.GetCVar(Vars.SurveysMaxParallelRequests), 1, 16);
    private bool Fresh => _catalog != null && (Now - _lastSuccess).TotalSeconds <=
        Math.Max(1, _cfg.GetCVar(Vars.SurveysCacheMaxAge));

    private sealed class RequestPool
    {
        public int Pending;
    }

    public override void Initialize()
    {
        base.Initialize();
        InitializeMessages();
        InitializeRound();
        SubscribeLocalEvent<PlayerAttachedEvent>(OnSurveyPlayerAttached);
        SubscribeNetworkEvent<SurveyInteractionEvent>(OnInteraction);
        SubscribeLocalEvent<PlayerJoinedLobbyEvent>(OnJoinedLobby);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnRoundRestartCleanup);
        SubscribeNetworkEvent<RequestSurveysEvent>(OnRequest);
        SubscribeNetworkEvent<PetitionRequestEvent>(OnPetition);
        SubscribeNetworkEvent<RequestSurveyLibraryEvent>(OnLibrary);
        SubscribeNetworkEvent<SubmitSurveyEvent>(OnSubmit);
        Subs.CVar(_cfg, Vars.SurveysEnabled, _ => Configure());
        Subs.CVar(_cfg, Vars.SurveysApiUrl, _ => Configure());
        Subs.CVar(_cfg, Vars.SurveysApiToken, _ => Configure());
        Subs.CVar(_cfg, Vars.SurveysServerId, _ => Configure());
        Subs.CVar(_cfg, Vars.SurveysApiTimeout, _ => Configure());
        Subs.CVar(_cfg, CCVars.ServerId, _ => Configure());
        Subs.CVar(_cfg, Vars.SurveysRefreshInterval, _ => RequestRefresh());
        Configure();
    }

    private void ResetClient()
    {
        _api?.Dispose();
        _api = null;
        _visits.Clear();
        _catalog = null;
        _unknownContexts = [];
        _authorNames.Clear();
        _rejectedForms = [];
        _newSignatures.Clear();
        _loads.Pending = _actions.Pending = _failures = 0;
        _refreshing = false;
        _nextRefresh = TimeSpan.Zero;
    }

    public override void Shutdown()
    {
        ResetClient();
        base.Shutdown();
    }

    private void Configure()
    {
        ResetClient();
        if (!_cfg.GetCVar(Vars.SurveysEnabled))
            return;

        _server = _cfg.GetCVar(Vars.SurveysServerId);
        if (string.IsNullOrWhiteSpace(_server))
            _server = _cfg.GetCVar(CCVars.ServerId);

        var token = _cfg.GetCVar(Vars.SurveysApiToken);
        if (_server is "" or "unknown_server_id" || _server.Length > 64 ||
            _server.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not ('-' or '_' or '.')) ||
            token.Length < 24 || token.Any(c => c is < '!' or > '~') ||
            !Uri.TryCreate(_cfg.GetCVar(Vars.SurveysApiUrl), UriKind.Absolute, out var url) ||
            !(url.Scheme == "https" || url.Scheme == "http" && url.IsLoopback) ||
            url.UserInfo.Length + url.Query.Length + url.Fragment.Length != 0)
        {
            Log.Warning("Surveys disabled: invalid server ID, token or API URL");
            return;
        }

        _api = new SurveyApiClient(url, _server, token, Math.Clamp(_cfg.GetCVar(Vars.SurveysApiTimeout), 1, 60));
        _prefetch = true;
        _api.Timed += (operation, status, elapsed) => _completions.Enqueue(() =>
            Log.Debug("Surveys HTTP {Operation}: status={Status}, elapsed={Elapsed} ms", operation, status, elapsed));
    }

    // Только очередь завершений пересекает границу игрового потока.
    private void Run<T>(SurveyApiClient client, RequestPool pool, Func<Task<T>> work, Action<T?> finish) where T : class
    {
        pool.Pending++;
        _ = Task.Run(async () =>
        {
            T? result = null;
            string? error = null;
            try
            {
                result = await work().ConfigureAwait(false);
            }
            catch (Exception e)
            {
                error = e is HttpRequestException { StatusCode: { } code }
                    ? $"HTTP {(int) code} ({code})"
                    : e.GetType().Name;
            }

            _completions.Enqueue(() =>
            {
                if (_api != client)
                    return;

                pool.Pending--;
                if (error != null)
                    Log.Warning("Survey request failed: {Error}", error);
                finish(result);
            });
        });
    }

    public bool RequestRefresh()
    {
        if (_api == null)
            return false;

        _nextRefresh = TimeSpan.Zero;
        return true;
    }

    public string GetStatus()
    {
        if (_api == null)
            return "Surveys inactive (disabled or configuration incomplete).";

        var age = _catalog == null ? "n/a" : $"{(Now - _lastSuccess).TotalSeconds:F0}s";
        var rejected = _rejectedForms.Length == 0 ? "none" : string.Join(", ", _rejectedForms);
        var unknown = _unknownContexts.Length == 0 ? "none" : string.Join(", ", _unknownContexts);
        return $"Server: {_server}, cached: {_catalog?.Forms.Length ?? 0}, age: {age}, " +
               $"fresh: {Fresh}, refresh failures: {_failures}, loading: {_loads.Pending}, sending: {_actions.Pending}, " +
               $"HTTP: {HttpRequests}, rejected surveys: {rejected}, " +
               $"unknown round contexts: {unknown}";
    }

    public override void Update(float frameTime)
    {
        while (_completions.TryDequeue(out var complete))
        {
            complete();
        }

        if (_api is not { } client)
            return;

        // При горячей смене настроек игроки уже могут находиться в лобби.
        if (_prefetch)
        {
            _prefetch = false;
            foreach (var session in _players.Sessions)
            {
                if (InLobby(session))
                {
                    _visits.TryAdd(session.UserId.UserId,
                        new Visit(session, Now + CatalogTimeout, false) { Passive = true });
                }
            }
        }

        // Обновление каталога всегда одно, поэтому свободного места среди загрузок не ждёт.
        if (!_refreshing && Now >= _nextRefresh)
        {
            _refreshing = true;
            _newSignatures.Clear();
            var current = _catalog;
            Run(client, _loads, () => client.RefreshAsync(current), OnRefreshed);
        }

        if (Now < _nextBatch)
            return;

        _nextBatch = Now + TimeSpan.FromMilliseconds(150);
        CheckReminders();
        CheckVisits(client);
    }

    private void OnRefreshed(SurveyCatalog? next)
    {
        _refreshing = false;
        _catalogGeneration++;
        if (next == null)
        {
            _failures = Math.Min(7, _failures + 1);
            _nextRefresh = Now + TimeSpan.FromSeconds(Math.Min(300, 5 << (_failures - 1)));
            return;
        }

        if (!ReferenceEquals(_catalog, next))
        {
            CheckRejected(next);
            CheckContexts(next);
        }

        // Не затираем более позднее подтверждение подписи старым ответом каталога.
        _catalog = WithSignatures(next, _newSignatures);
        if (!_loadingAuthors && next.PetitionAuthors.Count > 0)
            _ = LoadAuthors(next);
        _lastSuccess = Now;
        _failures = 0;
        var interval = Math.Min(_cfg.GetCVar(Vars.SurveysRefreshInterval), _cfg.GetCVar(Vars.SurveysCacheMaxAge));
        _nextRefresh = Now + TimeSpan.FromSeconds(Math.Max(1, interval));
    }

    private void CheckRejected(SurveyCatalog catalog)
    {
        if (_rejectedForms.SequenceEqual(catalog.Rejected))
            return;

        _rejectedForms = catalog.Rejected;
        if (_rejectedForms.Length > 0)
            Log.Warning("Surveys skipped, this build cannot read them: {Ids}", string.Join(", ", _rejectedForms));
    }

    private bool InLobby(ICommonSession session) =>
        _players.TryGetSessionById(session.UserId, out var connected) && connected == session &&
        _ticker.PlayerGameStatuses.TryGetValue(session.UserId, out var status) && status != PlayerGameStatus.JoinedGame;

    private bool IsGhost(ICommonSession session) =>
        session.AttachedEntity is { } entity && HasComp<GhostComponent>(entity);

    private bool CanUseSurveys(ICommonSession session) =>
        _players.TryGetSessionById(session.UserId, out var connected) && connected == session &&
        (InLobby(session) || IsGhost(session));

    private bool Current(Visit visit) =>
        _visits.GetValueOrDefault(visit.Id) == visit && CanUseSurveys(visit.Session);

    private bool TrySeconds(ICommonSession session, out long seconds)
    {
        seconds = 0;
        if (!_playtime.TryGetTrackerTimes(session, out var trackers))
            return false;

        seconds = Math.Max(0, (long) trackers.GetValueOrDefault(PlayTimeTrackingShared.TrackerOverall).TotalSeconds);
        return true;
    }
}
