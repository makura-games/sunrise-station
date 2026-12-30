using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Content.Server.Database;
using Content.Shared._Sunrise.Options;
using Content.Shared._Sunrise.SunriseCCVars;
using Robust.Server.Player;
using Robust.Shared;
using Robust.Shared.Configuration;
using Robust.Shared.Enums;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._Sunrise.Options;

/// <summary>
/// Принимает настройки игроков, сохраняет последний снимок каждого и публикует статистику.
/// </summary>
public sealed partial class SettingsMetricsSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IPrototypeManager _prototype = default!;
    [Dependency] private IServerDbManager _database = default!;

    private static readonly TimeSpan OnlinePublishInterval = TimeSpan.FromSeconds(15);
    private static readonly TimeSpan DatabaseRefreshInterval = TimeSpan.FromMinutes(30);
    private static readonly TimeSpan ActivePeriod = TimeSpan.FromDays(30);

    // Меньше клиентской задержки отправки, поэтому обычный клиент сюда не упирается.
    private static readonly TimeSpan MinReportInterval = TimeSpan.FromSeconds(5);

    private readonly CancellationTokenSource _shutdown = new();
    private readonly Dictionary<ICommonSession, Report> _online = new();
    private SettingsMetricsPublisher _publisher = default!;
    private SettingsSnapshotWriter _writer = default!;
    private TimeSpan _nextOnlinePublish;
    private TimeSpan _nextDatabaseRefresh;
    private bool _databaseRefreshing;
    private bool _onlineDirty;
    private bool _enabled;
    private bool _metricsEnabled;

    public override void Initialize()
    {
        base.Initialize();

        _publisher = new SettingsMetricsPublisher(_prototype);
        _writer = new SettingsSnapshotWriter(_database, Log);
        _nextDatabaseRefresh = _timing.RealTime + DatabaseRefreshInterval;

        Subs.CVar(_cfg, CVars.MetricsEnabled, value => _metricsEnabled = value, true);
        Subs.CVar(_cfg, SunriseCCVars.SettingsTelemetryEnabled, OnEnabledChanged, true);
        SubscribeNetworkEvent<SettingsMetricsReportEvent>(OnReport);
        _player.PlayerStatusChanged += OnPlayerStatusChanged;
    }

    public override void Shutdown()
    {
        base.Shutdown();

        _player.PlayerStatusChanged -= OnPlayerStatusChanged;
        _shutdown.Cancel();
        _shutdown.Dispose();
        _publisher.Clear();
    }

    private void OnEnabledChanged(bool enabled)
    {
        _enabled = enabled;
        if (enabled)
        {
            _onlineDirty = true;
            _nextDatabaseRefresh = TimeSpan.Zero;
            return;
        }

        _online.Clear();
        _writer.Clear();
        _publisher.Clear();
    }

    private void OnPlayerStatusChanged(object? sender, SessionStatusEventArgs args)
    {
        if (args.NewStatus == SessionStatus.Disconnected && _online.Remove(args.Session))
            _onlineDirty = true;
    }

    private void OnReport(SettingsMetricsReportEvent message, EntitySessionEventArgs args)
    {
        var session = args.SenderSession;
        if (!_enabled || session.Status == SessionStatus.Disconnected)
            return;

        var now = _timing.RealTime;
        if (_online.TryGetValue(session, out var previous) && now - previous.Received < MinReportInterval)
            return;

        if (!SettingsMetricsCatalog.IsValid(message.Values, _prototype))
            return;

        _online[session] = new Report(now, message.Values);
        _onlineDirty = true;
        _writer.Enqueue(session.UserId.UserId, message.Values, _shutdown.Token);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var now = _timing.RealTime;
        if (_enabled && _metricsEnabled && _onlineDirty && now >= _nextOnlinePublish)
        {
            _nextOnlinePublish = now + OnlinePublishInterval;
            _onlineDirty = false;
            PublishOnline();
        }

        if (!_databaseRefreshing && now >= _nextDatabaseRefresh)
        {
            _nextDatabaseRefresh = now + DatabaseRefreshInterval;
            _ = RefreshDatabaseAsync(_shutdown.Token);
        }
    }

    private void PublishOnline()
    {
        var changed = _online.Values
            .SelectMany(report => report.Values)
            .GroupBy(pair => (pair.Key, pair.Value))
            .Select(group => (group.Key.Key, group.Key.Value, group.Count()));
        _publisher.Publish("online", _online.Count, changed);
    }

    private async Task RefreshDatabaseAsync(CancellationToken cancel)
    {
        _databaseRefreshing = true;
        try
        {
            // Срок хранения действует и после выключения сбора: он обещан игроку в уведомлении.
            var retention = TimeSpan.FromDays(Math.Max(1, _cfg.GetCVar(SunriseCCVars.SettingsTelemetryRetentionDays)));
            await _database.DeletePlayerSettingsBeforeAsync(DateTime.UtcNow - retention, cancel);

            if (!_enabled || !_metricsEnabled)
                return;

            var statistics = await _database.GetPlayerSettingsStatisticsAsync(DateTime.UtcNow - ActivePeriod, cancel);

            // Сбор могли выключить, пока выполнялся запрос.
            if (!_enabled || cancel.IsCancellationRequested)
                return;

            _publisher.Publish("all", statistics.Players,
                statistics.Counts.Select(row => (row.Setting, row.Value, row.Total)));
            _publisher.Publish("active_30d", statistics.ActivePlayers,
                statistics.Counts.Where(row => row.Active > 0).Select(row => (row.Setting, row.Value, row.Active)));
        }
        catch (OperationCanceledException) when (cancel.IsCancellationRequested)
        {
            // Система выгружается, обновление больше не нужно.
        }
        catch (Exception e)
        {
            Log.Warning($"Failed to refresh player settings statistics: {e}");
        }
        finally
        {
            _databaseRefreshing = false;
        }
    }

    private sealed record Report(TimeSpan Received, Dictionary<string, string> Values);
}
