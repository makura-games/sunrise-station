using System.Threading;
using System.Threading.Tasks;

namespace Content.Server.Database;

public partial interface IServerDbManager
{
    Task<bool> SavePlayerSettingsAsync(Guid userId, DateTime seenUtc, IReadOnlyList<PlayerSettingValue> values, CancellationToken cancel = default);
    Task<bool> TouchPlayerSettingsAsync(Guid userId, DateTime previousUtc, DateTime seenUtc, CancellationToken cancel = default);
    Task<PlayerSettingsSnapshotData?> GetPlayerSettingsAsync(Guid userId, CancellationToken cancel = default);
    Task<List<SettingsPopulationData>> GetSettingsPopulationsAsync(DateTime activeSinceUtc, CancellationToken cancel = default);
}

public sealed partial class ServerDbManager
{
    public Task<bool> SavePlayerSettingsAsync(Guid userId, DateTime seenUtc, IReadOnlyList<PlayerSettingValue> values, CancellationToken cancel = default)
    {
        DbWriteOpsMetric.Inc();
        return RunDbCommand(() => _db.SavePlayerSettingsAsync(userId, seenUtc, values, cancel));
    }

    public Task<bool> TouchPlayerSettingsAsync(Guid userId, DateTime previousUtc, DateTime seenUtc, CancellationToken cancel = default)
    {
        DbWriteOpsMetric.Inc();
        return RunDbCommand(() => _db.TouchPlayerSettingsAsync(userId, previousUtc, seenUtc, cancel));
    }

    public Task<PlayerSettingsSnapshotData?> GetPlayerSettingsAsync(Guid userId, CancellationToken cancel = default)
    {
        DbReadOpsMetric.Inc();
        return RunDbCommand(() => _db.GetPlayerSettingsAsync(userId, cancel));
    }

    public Task<List<SettingsPopulationData>> GetSettingsPopulationsAsync(DateTime activeSinceUtc, CancellationToken cancel = default)
    {
        DbReadOpsMetric.Inc();
        return RunDbCommand(() => _db.GetSettingsPopulationsAsync(activeSinceUtc, cancel));
    }
}

public sealed record PlayerSettingValue(string Setting, string Value);
public sealed record PlayerSettingCount(string Setting, string Value, int Count);
public sealed record PlayerSettingsSnapshotData(Guid UserId, DateTime LastSeenUtc, IReadOnlyList<PlayerSettingValue> Values);
public sealed record SettingsPopulationData(string Population, int Players, List<PlayerSettingCount> Counts);
