using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Robust.Shared.Asynchronous;
using Content.Server.Database;
using Content.Shared._Sunrise.Options;

namespace Content.Server._Sunrise.Options;

public sealed partial class SettingsMetricsSystem
{
    [Dependency] private IServerDbManager _database = default!;

    private static readonly TimeSpan HeartbeatInterval = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan AggregateInterval = TimeSpan.FromMinutes(10);
    private static readonly TimeSpan WriteInterval = TimeSpan.FromMinutes(1);
    private const int MaxRetries = 3;
    [Dependency] private ITaskManager _tasks = default!;
    private readonly CancellationTokenSource _stop = new();

    private static readonly HashSet<(string Setting, string Value)> KnownValues = SettingsMetricsCatalog.Settings
        .Where(setting => setting.KeyFunction == null)
        .SelectMany(setting => setting.Labels.Select(value => (setting.Name, value))).ToHashSet();

    private static readonly HashSet<string> BindingSettings = SettingsMetricsCatalog.Settings
        .Where(setting => setting.KeyFunction != null).Select(setting => setting.Name).ToHashSet();

    private readonly Dictionary<Guid, UserState> _users = new();
    private readonly HashSet<(string Population, string Setting, string Value)> _published = new();
    private Task<List<SettingsPopulationData>>? _aggregateTask;
    private Task<bool>? _write;
    private UserState? _writing;
    private TimeSpan _nextAggregate;
    private TimeSpan _nextScan;
    private bool _stopped;

    private void QueueSnapshot(Guid userId, ushort[] values)
    {
        if (!_users.TryGetValue(userId, out var user))
            _users.Add(userId, user = new UserState(userId));

        user.LastResponse = _timing.RealTime;
        user.Latest = new Snapshot(DateTime.UtcNow, values);
        _nextScan = TimeSpan.Zero;
    }

    private void UpdatePersistence()
    {
        if (_stopped)
            return;

        var now = _timing.RealTime;
        if (_write is { IsCompleted: true })
        {
            var user = _writing!;
            try
            {
                CompleteWrite(user, _write.GetAwaiter().GetResult());
            }
            catch (Exception exception)
            {
                Log.Error($"Failed to persist player settings: {exception}");
                user.NextWrite = now + WriteInterval * (1 << user.Failures);
                if (++user.Failures > MaxRetries)
                {
                    user.Latest = null;
                    user.Failures = 0;
                }
            }

            _write = null;
            _writing = null;
            _nextScan = TimeSpan.Zero;
        }

        if (_aggregateTask is { IsCompleted: true })
        {
            try
            {
                var populations = _aggregateTask.GetAwaiter().GetResult();
                if (_enabled)
                {
                    foreach (var population in populations)
                        PublishPopulation(population.Population, population.Players, population.Counts);
                }
            }
            catch (Exception exception)
            {
                Log.Error($"Failed to aggregate player settings: {exception}");
            }

            _aggregateTask = null;
            _nextAggregate = now + AggregateInterval;
        }

        if (!_enabled)
            return;

        if (_aggregateTask == null && now >= _nextAggregate)
            _aggregateTask = _database.GetSettingsPopulationsAsync(DateTime.UtcNow - TimeSpan.FromDays(30), _stop.Token);

        if (_write != null || now < _nextScan)
            return;

        _nextScan = now + TimeSpan.FromSeconds(1);
        // В .NET удаление текущей записи словаря не инвалидирует перечислитель.
        foreach (var (id, user) in _users)
        {
            if (user.NextWrite > now)
                continue;
            if (!NeedsWrite(user))
            {
                if (now - user.LastResponse >= HeartbeatInterval)
                    _users.Remove(id);
                continue;
            }

            _writing = user;
            user.NextWrite = now + WriteInterval;
            _write = SaveAsync(user, _stop.Token);
            break;
        }
    }

    private static bool NeedsWrite(UserState user)
    {
        if (user.Latest is not { } latest)
            return false;

        return user.Saved is not { } saved || latest.SeenUtc - saved.SeenUtc >= HeartbeatInterval ||
               !saved.Values.AsSpan().SequenceEqual(latest.Values);
    }

    private Task<bool> SaveAsync(UserState user, CancellationToken cancel)
    {
        var latest = user.InFlight = user.Latest!;
        if (user.Saved is { } saved && saved.Values.AsSpan().SequenceEqual(latest.Values))
            return _database.TouchPlayerSettingsAsync(user.Id, saved.SeenUtc, latest.SeenUtc, cancel);

        return _database.SavePlayerSettingsAsync(user.Id, latest.SeenUtc, ToStoredValues(latest.Values), cancel);
    }

    private static void CompleteWrite(UserState user, bool saved)
    {
        user.Failures = 0;
        user.Saved = saved ? user.InFlight : null;
        if (user.Latest == user.InFlight)
            user.Latest = null;
        user.InFlight = null;
    }

    /// <summary>Завершает запись до закрытия БД. Повторный вызов из Shutdown безопасен.</summary>
    public void FlushPendingSettings()
    {
        if (_stopped)
            return;
        _stopped = true;
        // Оставляем время на сохранение игрового времени и закрытие БД.
        _stop.CancelAfter(TimeSpan.FromSeconds(5));
        try
        {
            _tasks.BlockWaitOnTask(DrainAsync().WaitAsync(_stop.Token));
        }
        catch (Exception exception)
        {
            Log.Error($"Settings shutdown interrupted: {exception}");
        }
        finally
        {
            _stop.Cancel();
            _stop.Dispose();
        }
    }

    private async Task DrainAsync()
    {
        var cancel = _stop.Token;
        var users = _users.Values.ToArray();
        var writing = _writing;
        var write = _write;
        var aggregate = _aggregateTask;
        _users.Clear();
        _writing = null;
        _write = null;
        _aggregateTask = null;

        if (write != null)
        {
            try
            {
                CompleteWrite(writing!, await write.ConfigureAwait(false));
            }
            catch (Exception exception)
            {
                Log.Error($"Settings write failed before shutdown: {exception}");
            }
        }

        foreach (var user in users)
        {
            if (cancel.IsCancellationRequested)
                break;
            if (!NeedsWrite(user))
                continue;
            try
            {
                await SaveAsync(user, cancel).ConfigureAwait(false);
            }
            catch (Exception exception)
            {
                Log.Error($"Failed to flush player settings: {exception}");
            }
        }

        if (aggregate != null)
        {
            try
            {
                await aggregate.ConfigureAwait(false);
            }
            catch (Exception exception)
            {
                Log.Error($"Settings aggregation failed during shutdown: {exception}");
            }
        }
    }

    private static PlayerSettingValue[] ToStoredValues(ushort[] values)
    {
        return values.Select((value, index) =>
        {
            var setting = SettingsMetricsCatalog.Settings[index];
            return new PlayerSettingValue(setting.Name, setting.Labels[value]);
        }).ToArray();
    }

    private void PublishPopulation(string population, int players, IEnumerable<PlayerSettingCount> counts)
    {
        const int bindingLimit = 8;
        var stale = _published.Where(key => key.Population == population).ToHashSet();
        Respondents.WithLabels(population).Set(players);

        void Publish(string setting, string value, int count)
        {
            var key = (population, setting, value);
            Players.WithLabels(population, setting, value).Set(count);
            stale.Remove(key);
            _published.Add(key);
        }

        foreach (var group in counts.GroupBy(count => count.Setting))
        {
            if (!BindingSettings.Contains(group.Key))
            {
                foreach (var count in group)
                {
                    if (KnownValues.Contains((group.Key, count.Value)))
                        Publish(group.Key, count.Value, count.Count);
                }
                continue;
            }

            // Точные комбинации остаются в БД. Число рядов ограничено для каждого действия.
            var other = 0;
            var shown = 0;
            foreach (var count in group.OrderByDescending(c => c.Count).ThenBy(c => c.Value, StringComparer.Ordinal))
            {
                if (shown >= bindingLimit || count.Value == "other" || !SettingsKeyBindingEncoding.IsKnownLabel(count.Value))
                {
                    other += count.Count;
                    continue;
                }

                Publish(group.Key, count.Value, count.Count);
                shown++;
            }
            if (other > 0)
                Publish(group.Key, "other", other);
        }

        foreach (var key in stale)
        {
            Players.WithLabels(key.Population, key.Setting, key.Value).Remove();
            _published.Remove(key);
        }
    }

    private sealed record Snapshot(DateTime SeenUtc, ushort[] Values);

    private sealed class UserState(Guid id)
    {
        public readonly Guid Id = id;
        public Snapshot? Latest;
        public Snapshot? InFlight;
        public Snapshot? Saved;
        public TimeSpan NextWrite;
        public TimeSpan LastResponse;
        public int Failures;
    }
}
