using System.Threading;
using System.Threading.Tasks;

namespace Content.Server.Database;

public partial interface IServerDbManager
{
    Task SavePlayerSettingsAsync(Guid userId, DateTime seenUtc, IReadOnlyDictionary<string, string> values, CancellationToken cancel = default);
    Task<int> DeletePlayerSettingsBeforeAsync(DateTime cutoffUtc, CancellationToken cancel = default);
    Task<PlayerSettingsStatistics> GetPlayerSettingsStatisticsAsync(DateTime activeSinceUtc, CancellationToken cancel = default);
}

public sealed partial class ServerDbManager
{
    public Task SavePlayerSettingsAsync(Guid userId, DateTime seenUtc, IReadOnlyDictionary<string, string> values, CancellationToken cancel = default)
    {
        DbWriteOpsMetric.Inc();
        return RunDbCommand(() => _db.SavePlayerSettingsAsync(userId, seenUtc, values, cancel));
    }

    public Task<int> DeletePlayerSettingsBeforeAsync(DateTime cutoffUtc, CancellationToken cancel = default)
    {
        DbWriteOpsMetric.Inc();
        return RunDbCommand(() => _db.DeletePlayerSettingsBeforeAsync(cutoffUtc, cancel));
    }

    public Task<PlayerSettingsStatistics> GetPlayerSettingsStatisticsAsync(DateTime activeSinceUtc, CancellationToken cancel = default)
    {
        DbReadOpsMetric.Inc();
        return RunDbCommand(() => _db.GetPlayerSettingsStatisticsAsync(activeSinceUtc, cancel));
    }
}

/// <summary>
/// Число игроков с одним значением настройки: всего и среди активных.
/// </summary>
public sealed record PlayerSettingCount(string Setting, string Value, int Total, int Active);

/// <summary>
/// Размеры аудиторий и счётчики настроек, отличающихся от значений по умолчанию.
/// </summary>
public sealed record PlayerSettingsStatistics(int Players, int ActivePlayers, List<PlayerSettingCount> Counts);
