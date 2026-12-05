using System.Threading;
using System.Threading.Tasks;
using Content.Server.Database;
using Content.Shared._Sunrise.SunriseCCVars;
using Prometheus;

namespace Content.Server._Sunrise.GameplayMetrics;

/// <summary>
/// Метрики аудитории из базы данных: уникальные и новые игроки за окно и когортное удержание новых игроков.
/// </summary>
public sealed partial class MetricsSystem
{
    private static readonly AudienceWindow[] AudienceWindows =
    [
        new("1d", TimeSpan.FromDays(1)),
        new("7d", TimeSpan.FromDays(7)),
        new("30d", TimeSpan.FromDays(30)),
    ];

    // Когорта — новые игроки за несколько календарных дней подряд: одна когорта в день слишком шумная.
    private const int CohortDays = 7;

    // Дни считаются от календарного дня первого входа: d1 — вернулся на следующий день, w1 — в любой из дней 1–7.
    private static readonly RetentionSpec[] RetentionSpecs =
    [
        new("d1", 1, 1),
        new("d7", 7, 7),
        new("d30", 30, 30),
        new("w1", 1, 7),
    ];

    private static readonly Gauge AudienceUniquePlayers = Metrics.CreateGauge(
        "ss14_audience_unique_players",
        "Unique players that successfully connected to this server within the rolling window.",
        new GaugeConfiguration { LabelNames = ["window"] });

    private static readonly Gauge AudienceNewPlayers = Metrics.CreateGauge(
        "ss14_audience_new_players",
        "Unique players first seen in the database within the rolling window that connected to this server.",
        new GaugeConfiguration { LabelNames = ["window"] });

    private static readonly Gauge RetentionCohortPlayers = Metrics.CreateGauge(
        "ss14_retention_cohort_players",
        "New players of the latest fully observed 7-day cohort for each retention period.",
        new GaugeConfiguration { LabelNames = ["retention"] });

    private static readonly Gauge RetentionReturnedPlayers = Metrics.CreateGauge(
        "ss14_retention_returned_players",
        "Players of the cohort that came back to this server during the retention period.",
        new GaugeConfiguration { LabelNames = ["retention"] });

    private static readonly Gauge AudienceMetricsLastRefreshUnixTime = Metrics.CreateGauge(
        "ss14_audience_metrics_last_refresh_unixtime",
        "Unix timestamp of the last successful audience metrics refresh.");

    private CancellationTokenSource? _audienceCancel;
    private TimeSpan _audienceRefreshInterval;
    private TimeSpan _nextAudienceRefresh;
    private TimeSpan _retentionUtcOffset;
    private bool _audienceRefreshing;

    // Когорты меняются только со сменой локального дня, поэтому пересчитываются раз в день.
    private DateTime? _lastRetentionDay;

    private void InitializeAudience()
    {
        _audienceCancel = new CancellationTokenSource();

        Subs.CVar(_cfg, SunriseCCVars.MetricsAudienceRefreshInterval, value => _audienceRefreshInterval = value, true);
        Subs.CVar(_cfg, SunriseCCVars.MetricsRetentionUtcOffsetHours, value =>
        {
            _retentionUtcOffset = TimeSpan.FromHours(value);
            _lastRetentionDay = null;
        }, true);
    }

    private void ShutdownAudience()
    {
        _audienceCancel?.Cancel();
        _audienceCancel?.Dispose();
        _audienceCancel = null;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        // Без Prometheus гейджи никто не собирает, и ходить за ними в базу незачем.
        if (!_metricsEnabled || _audienceRefreshing || _audienceCancel == null)
            return;

        var now = _gameTiming.RealTime;
        if (now < _nextAudienceRefresh)
            return;

        _nextAudienceRefresh = now + _audienceRefreshInterval;
        _audienceRefreshing = true;
        _ = RefreshAudienceMetricsAsync(_audienceCancel.Token);
    }

    private async Task RefreshAudienceMetricsAsync(CancellationToken cancel)
    {
        try
        {
            var server = await _dbEntry.ServerEntity;
            var now = DateTime.UtcNow;

            var maxWindow = TimeSpan.Zero;
            foreach (var window in AudienceWindows)
            {
                if (window.Length > maxWindow)
                    maxWindow = window.Length;
            }

            var players = await _db.GetAudiencePlayersAsync(server.Id, now - maxWindow, cancel);
            ApplyAudience(players, now);

            var offset = _retentionUtcOffset;
            var today = ToLocalDay(now, offset);
            if (_lastRetentionDay != today)
            {
                var maxLastDay = 0;
                foreach (var spec in RetentionSpecs)
                {
                    maxLastDay = Math.Max(maxLastDay, spec.LastDay);
                }

                // Самый ранний день самой старой когорты и конец самой свежей (today - 2 включительно).
                var firstSeenFrom = FromLocalDay(today.AddDays(-(maxLastDay + CohortDays)), offset);
                var firstSeenTo = FromLocalDay(today.AddDays(-1), offset);
                var connections = await _db.GetNewPlayerConnectionsAsync(server.Id, firstSeenFrom, firstSeenTo, cancel);

                ApplyRetention(connections, today, offset);
                _lastRetentionDay = today;
            }

            AudienceMetricsLastRefreshUnixTime.Set(DateTimeOffset.UtcNow.ToUnixTimeSeconds());
        }
        catch (OperationCanceledException) when (cancel.IsCancellationRequested)
        {
            // Система выгружается, обновление больше не нужно.
        }
        catch (Exception e)
        {
            Log.Warning($"Failed to refresh audience metrics: {e}");
        }
        finally
        {
            _audienceRefreshing = false;
        }
    }

    private static void ApplyAudience(List<AudiencePlayer> players, DateTime now)
    {
        foreach (var window in AudienceWindows)
        {
            var since = now - window.Length;
            var unique = 0;
            var newPlayers = 0;

            foreach (var player in players)
            {
                if (player.LastConnectionTime < since)
                    continue;

                unique++;

                // Новым считается игрок, впервые появившийся в базе внутри окна.
                if (player.FirstSeenTime >= since)
                    newPlayers++;
            }

            AudienceUniquePlayers.WithLabels(window.Label).Set(unique);
            AudienceNewPlayers.WithLabels(window.Label).Set(newPlayers);
        }
    }

    private static void ApplyRetention(List<NewPlayerConnection> connections, DateTime today, TimeSpan offset)
    {
        var players = new Dictionary<Guid, (DateTime FirstDay, HashSet<DateTime> ActiveDays)>();
        foreach (var connection in connections)
        {
            if (!players.TryGetValue(connection.UserId, out var player))
            {
                player = (ToLocalDay(connection.FirstSeenTime, offset), new HashSet<DateTime>());
                players[connection.UserId] = player;
            }

            player.ActiveDays.Add(ToLocalDay(connection.ConnectionTime, offset));
        }

        foreach (var spec in RetentionSpecs)
        {
            // Берём самую свежую когорту, у которой период возврата уже полностью прошёл у всех её дней.
            var newestDay = today.AddDays(-(spec.LastDay + 1));
            var oldestDay = newestDay.AddDays(-(CohortDays - 1));
            var cohort = 0;
            var returned = 0;

            foreach (var (firstDay, activeDays) in players.Values)
            {
                if (firstDay < oldestDay || firstDay > newestDay)
                    continue;

                // В когорту входят только новые игроки, в первый же день зашедшие именно на этот сервер.
                if (!activeDays.Contains(firstDay))
                    continue;

                cohort++;

                // Возврат считается от собственного первого дня игрока.
                for (var day = spec.FirstDay; day <= spec.LastDay; day++)
                {
                    if (!activeDays.Contains(firstDay.AddDays(day)))
                        continue;

                    returned++;
                    break;
                }
            }

            RetentionCohortPlayers.WithLabels(spec.Label).Set(cohort);
            RetentionReturnedPlayers.WithLabels(spec.Label).Set(returned);
        }
    }

    private static DateTime ToLocalDay(DateTime utc, TimeSpan offset)
    {
        return DateTime.SpecifyKind((utc + offset).Date, DateTimeKind.Unspecified);
    }

    private static DateTime FromLocalDay(DateTime localDay, TimeSpan offset)
    {
        return DateTime.SpecifyKind(localDay - offset, DateTimeKind.Utc);
    }

    private readonly record struct AudienceWindow(string Label, TimeSpan Length);

    private readonly record struct RetentionSpec(string Label, int FirstDay, int LastDay);
}
