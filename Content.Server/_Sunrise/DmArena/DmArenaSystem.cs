using Content.Server.EUI;
using Content.Server.GameTicking;
using Content.Server.Mind;
using Content.Server.Popups;
using Content.Shared._Sunrise.DmArena;
using Content.Shared._Sunrise.SunriseCCVars;
using Content.Shared.GameTicking;
using Content.Shared.Ghost.Components;
using Content.Shared.Mobs.Systems;
using Robust.Server.Player;
using Robust.Shared.Configuration;
using Robust.Shared.Containers;
using Robust.Shared.Enums;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._Sunrise.DmArena;

public sealed partial class DmArenaSystem : EntitySystem
{
    // Эта часть: настройки, статус и жизненный цикл арены

    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private GameTicker _ticker = default!;
    [Dependency] private EuiManager _eui = default!;
    [Dependency] private PopupSystem _popup = default!;
    [Dependency] private MindSystem _mind = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private DmArenaMindSwapSystem _mindSwap = default!;
    [Dependency] private SharedContainerSystem _container = default!;

    [Dependency] private EntityQuery<DmArenaFighterComponent> _fighterQuery = default!;
    [Dependency] private EntityQuery<DmArenaRuleComponent> _ruleQuery = default!;
    [Dependency] private EntityQuery<GhostComponent> _ghostQuery = default!;

    private static readonly EntProtoId RulePrototype = "SunriseDmArenaRule";
    private static readonly TimeSpan CheckInterval = TimeSpan.FromSeconds(1);

    /// <summary>
    /// Запрещать ли выход во время боя.
    /// </summary>
    public bool DebugCombatLock = true;

    /// <summary>
    /// Скрытые из магазина снаряжения.
    /// </summary>
    public readonly HashSet<string> DebugDisabledItems = new();

    /// <summary>
    /// Игроки без задержки возрождения.
    /// </summary>
    public readonly HashSet<NetUserId> DebugNoCooldown = new();

    /// <summary>
    /// Игроки, выходящие на арену животными.
    /// </summary>
    public readonly HashSet<NetUserId> DebugRofls = new();

    private readonly Dictionary<ICommonSession, DmArenaKitEui> _activeEuis = new();
    private readonly List<EntityUid> _fightersBuffer = new();

    private EntityUid? _ruleEntity;
    private bool _loadFailed;
    private bool _enabled;
    private bool _openedManually;
    private bool _refillOnKill;
    private TimeSpan _preloadAfter;
    private TimeSpan _playerOpenAfter;
    private TimeSpan _nextCheck;
    private (int Count, bool Open, TimeSpan? OpensAt)? _lastSent;

    private DmArenaRuleComponent? CurrentRule => _ruleQuery.CompOrNull(_ruleEntity ?? EntityUid.Invalid);

    private bool IsPreloadDue => _enabled
        && _ticker.RunLevel == GameRunLevel.InRound
        && (_openedManually || _ticker.RoundDuration() >= _preloadAfter);

    private TimeSpan PlayerOpenDelay => _playerOpenAfter >= _preloadAfter ? _playerOpenAfter : _preloadAfter;

    private bool IsOpen => _enabled
        && CurrentRule?.ArenaMap != null
        && (_openedManually
            || _ticker.RunLevel == GameRunLevel.InRound && _ticker.RoundDuration() >= PlayerOpenDelay);

    private TimeSpan? OpensAt
    {
        get
        {
            if (!_enabled || _openedManually || _ticker.RunLevel != GameRunLevel.InRound)
                return null;

            var opensAt = _ticker.RoundStartTimeSpan + PlayerOpenDelay;
            return _timing.CurTime < opensAt ? opensAt : null;
        }
    }

    public override void Initialize()
    {
        base.Initialize();

        Subs.CVar(_cfg, SunriseCCVars.DmArenaRefill, value => _refillOnKill = value, true);
        Subs.CVar(_cfg, SunriseCCVars.DmArenaEnabled, OnEnabledChanged, true);
        Subs.CVar(_cfg, SunriseCCVars.DmArenaOpenDelay, value => _preloadAfter = Minutes(value), true);
        Subs.CVar(_cfg, SunriseCCVars.DmArenaPlayerOpenDelay, value => _playerOpenAfter = Minutes(value), true);

        _player.PlayerStatusChanged += OnPlayerStatusChanged;
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _player.PlayerStatusChanged -= OnPlayerStatusChanged;
    }

    private void OnPlayerStatusChanged(object? sender, SessionStatusEventArgs args)
    {
        if (args.NewStatus == SessionStatus.Disconnected)
        {
            DebugNoCooldown.Remove(args.Session.UserId);
            DebugRofls.Remove(args.Session.UserId);
            _activeEuis.Remove(args.Session);
        }
        else if (args.NewStatus == SessionStatus.InGame)
        {
            SendStatus(args.Session);
        }
    }

    [SubscribeLocalEvent]
    private void OnPlayerAttached(PlayerAttachedEvent args)
    {
        if (_ghostQuery.HasComp(args.Entity))
            SendStatus(args.Player);
    }

    [SubscribeLocalEvent]
    private void OnRoundStarted(RoundStartedEvent args)
    {
        _nextCheck = TimeSpan.Zero;
        BroadcastStatus();
    }

    [SubscribeLocalEvent]
    private void OnRoundCleanup(RoundRestartCleanupEvent args)
    {
        CloseEuis();
        ResetDebug();
        _openedManually = false;
        _loadFailed = false;
        _nextCheck = TimeSpan.Zero;
        _lastSent = null;

        if (CurrentRule is { } rule)
        {
            var fighters = EntityQueryEnumerator<DmArenaFighterComponent>();
            while (fighters.MoveNext(out var uid, out _))
            {
                _mindSwap.TryRestoreAsGhost(uid);
                QueueDel(uid);
            }

            rule.Players.Clear();
            rule.ArenaMap = null;
        }

        var dormant = EntityQueryEnumerator<DmArenaDormantBodyComponent>();
        while (dormant.MoveNext(out var uid, out _))
        {
            RemCompDeferred<DmArenaDormantBodyComponent>(uid);
        }

        _ruleEntity = null;
        BroadcastStatus();
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        if (_timing.CurTime >= _nextCheck)
        {
            _nextCheck = _timing.CurTime + CheckInterval;

            // Кнопка обновляется раньше загрузки карты: сбой загрузки не должен её замораживать
            BroadcastStatus();

            if (IsPreloadDue)
                EnsureRule();
        }

        if (CurrentRule is not { ArenaMap: not null } rule || _timing.CurTime < rule.NextCleanup)
            return;

        rule.NextCleanup = _timing.CurTime + rule.CleanupInterval;
        SweepLooseItems(rule);
    }

    /// <summary>
    /// Открывает арену в текущем раунде и разрешает повторную загрузку карты.
    /// </summary>
    public void OpenManually()
    {
        _openedManually = true;
        _loadFailed = false;

        if (IsPreloadDue)
            EnsureRule();

        BroadcastStatus();
    }

    /// <summary>
    /// Сбрасывает отладочные настройки; CVar не меняет.
    /// </summary>
    public void ResetDebug()
    {
        DebugCombatLock = true;
        DebugDisabledItems.Clear();
        DebugNoCooldown.Clear();
        DebugRofls.Clear();
    }

    private void EnsureRule()
    {
        if (_loadFailed || _ruleEntity is { } existing && !TerminatingOrDeleted(existing))
            return;

        // Флаг до запуска: после ошибки карта не должна грузиться заново каждую секунду
        _loadFailed = true;

        if (!_ticker.StartGameRule(RulePrototype, out var started)
            || _ruleQuery.CompOrNull(started) is not { ArenaMap: not null })
        {
            Log.Error($"Не удалось запустить правило ДМ арены {RulePrototype}");
            return;
        }

        _ruleEntity = started;
        _loadFailed = false;
    }

    private void OnEnabledChanged(bool value)
    {
        _enabled = value;

        if (!value)
        {
            CloseEuis();

            _fightersBuffer.Clear();
            var query = EntityQueryEnumerator<DmArenaFighterComponent>();
            while (query.MoveNext(out var uid, out _))
            {
                _fightersBuffer.Add(uid);
            }

            foreach (var uid in _fightersBuffer)
            {
                LeaveArena(uid);
            }
        }

        BroadcastStatus();
    }

    private DmArenaStatusEvent GetStatus()
    {
        return new DmArenaStatusEvent(CurrentRule?.Players.Count ?? 0, IsOpen, OpensAt);
    }

    private void SendStatus(ICommonSession session)
    {
        RaiseNetworkEvent(GetStatus(), session);
    }

    private void BroadcastStatus()
    {
        var status = GetStatus();
        var sent = (status.Count, status.Open, status.OpensAt);

        if (sent == _lastSent)
            return;

        _lastSent = sent;
        RefreshLoadouts();

        var ghosts = EntityQueryEnumerator<GhostComponent, ActorComponent>();
        while (ghosts.MoveNext(out _, out _, out var actor))
        {
            RaiseNetworkEvent(status, actor.PlayerSession);
        }
    }

    private static TimeSpan Minutes(int value)
    {
        return TimeSpan.FromMinutes(Math.Max(0, value));
    }
}
