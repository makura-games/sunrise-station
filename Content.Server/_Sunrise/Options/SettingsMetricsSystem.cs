using System.Linq;
using Content.Shared._Sunrise.Options;
using Content.Shared._Sunrise.SunriseCCVars;
using Robust.Shared.Configuration;
using Prometheus;
using Robust.Server.Player;
using Robust.Shared.Enums;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Server._Sunrise.Options;

/// <summary>
/// Распределение последних снимков из БД и отдельный срез текущего онлайна.
/// Идентификаторы игроков не попадают в метки Prometheus.
/// </summary>
public sealed partial class SettingsMetricsSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IGameTiming _timing = default!;

    private static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(15);

    private static readonly Gauge Players = Metrics.CreateGauge(
        "sunrise_player_settings",
        "Players by population and normalized client setting value.",
        new GaugeConfiguration { LabelNames = ["population", "setting", "value"] });

    private static readonly Gauge Respondents = Metrics.CreateGauge(
        "sunrise_player_settings_respondents",
        "Players with a valid settings snapshot by population.",
        new GaugeConfiguration { LabelNames = ["population"] });

    private readonly Dictionary<ICommonSession, ushort[]> _snapshots = new();
    private readonly Dictionary<ICommonSession, int> _requests = new();
    private TimeSpan _nextPoll;
    private int _requestId;
    private bool _enabled;
    private bool _onlineDirty;
    private readonly Dictionary<(string Setting, string Value), int> _online = new();

    public override void Initialize()
    {
        base.Initialize();
        Subs.CVar(_cfg, SunriseCCVars.SettingsTelemetryEnabled, OnEnabledChanged, true);
        SubscribeNetworkEvent<SettingsMetricsResponseEvent>(OnResponse);
        _player.PlayerStatusChanged += OnPlayerStatusChanged;
    }

    public override void Shutdown()
    {
        FlushPendingSettings();
        _player.PlayerStatusChanged -= OnPlayerStatusChanged;
        ClearMetrics();
        base.Shutdown();
    }

    private void OnEnabledChanged(bool enabled)
    {
        _enabled = enabled;
        _nextPoll = _nextAggregate = TimeSpan.Zero;
        if (enabled)
            return;

        // Не принимаем запоздалые ответы и не записываем ожидающие снимки.
        _users.Clear();
        ClearMetrics();
    }

    private void ClearMetrics()
    {
        _snapshots.Clear();
        _requests.Clear();
        _online.Clear();
        _onlineDirty = false;
        foreach (var (population, setting, value) in _published)
            Players.WithLabels(population, setting, value).Remove();
        _published.Clear();
        foreach (var population in new[] { "online", "all", "active_30d" })
            Respondents.WithLabels(population).Remove();
    }

    private void OnPlayerStatusChanged(object? sender, SessionStatusEventArgs args)
    {
        if (_enabled && args.NewStatus == SessionStatus.Connected)
            Request(args.Session);

        if (args.NewStatus != SessionStatus.Disconnected)
            return;

        _requests.Remove(args.Session);
        if (!_snapshots.Remove(args.Session, out var previous))
            return;

        Adjust(previous, -1);
    }

    private void OnResponse(SettingsMetricsResponseEvent message, EntitySessionEventArgs args)
    {
        var session = args.SenderSession;
        if (!_enabled || _stopped || session.Status == SessionStatus.Disconnected ||
            !_requests.TryGetValue(session, out var requestId) || requestId != message.RequestId ||
            message.Version != SettingsMetricsCatalog.Version || !SettingsMetricsCatalog.IsValid(message.Values))
            return;

        // Повторные и незапрошенные ответы не могут увеличить счётчики.
        _requests.Remove(session);
        if (_snapshots.TryGetValue(session, out var previous))
        {
            if (previous.AsSpan().SequenceEqual(message.Values))
            {
                QueueSnapshot(session.UserId.UserId, previous);
                return;
            }

            Adjust(previous, -1, message.Values);
        }

        _snapshots[session] = message.Values;
        Adjust(message.Values, 1, previous);
        QueueSnapshot(session.UserId.UserId, message.Values);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        UpdatePersistence();
        if (!_enabled || _stopped || _timing.RealTime < _nextPoll)
            return;

        _nextPoll = _timing.RealTime + PollInterval;
        if (_onlineDirty)
        {
            PublishPopulation("online", _snapshots.Count, _online.Select(pair =>
                new Content.Server.Database.PlayerSettingCount(pair.Key.Setting, pair.Key.Value, pair.Value)));
            _onlineDirty = false;
        }

        foreach (var session in _player.Sessions)
        {
            if (session.Status is SessionStatus.Connected or SessionStatus.InGame)
                Request(session);
        }
    }

    private void Request(ICommonSession session)
    {
        var requestId = unchecked(++_requestId);
        _requests[session] = requestId;
        RaiseNetworkEvent(new SettingsMetricsRequestEvent(requestId), session.Channel);
    }

    private void Adjust(ushort[] values, int change, ushort[]? other = null)
    {
        for (var i = 0; i < values.Length; i++)
        {
            if (other != null && other[i] == values[i])
                continue;

            var setting = SettingsMetricsCatalog.Settings[i];
            var key = (setting.Name, setting.Labels[values[i]]);
            var count = _online.GetValueOrDefault(key) + change;
            if (count == 0)
                _online.Remove(key);
            else
                _online[key] = count;
            _onlineDirty = true;
        }
    }
}
