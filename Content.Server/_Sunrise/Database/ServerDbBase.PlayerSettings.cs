using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;

namespace Content.Server.Database;

public abstract partial class ServerDbBase
{
    /// <summary>
    /// Атомарно заменяет снимок, не позволяя запоздавшей записи перезаписать более свежие данные.
    /// ON CONFLICT поддерживается обоими движками и блокирует строку на время транзакции.
    /// </summary>
    public async Task<bool> SavePlayerSettingsAsync(Guid userId, DateTime seenUtc, IReadOnlyList<PlayerSettingValue> values, CancellationToken cancel = default)
    {
        if (seenUtc.Kind != DateTimeKind.Utc)
            throw new ArgumentException("Settings timestamp must be UTC.", nameof(seenUtc));
        if (values.Count is 0 or > 512 || values.Any(value =>
                string.IsNullOrEmpty(value.Setting) || value.Setting.Length > 160 ||
                string.IsNullOrEmpty(value.Value) || value.Value.Length > 128) ||
            values.Select(value => value.Setting).Distinct().Count() != values.Count)
            throw new ArgumentException("Invalid settings snapshot.", nameof(values));

        await using var db = await GetDb(cancel);
        var context = db.DbContext;
        await using var transaction = await context.Database.BeginTransactionAsync(cancel);
        var changed = await context.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO sunrise_player_settings_snapshot (user_id, last_seen_utc)
            VALUES ({userId}, {seenUtc})
            ON CONFLICT (user_id) DO UPDATE SET last_seen_utc = EXCLUDED.last_seen_utc
            WHERE sunrise_player_settings_snapshot.last_seen_utc < EXCLUDED.last_seen_utc
            """, cancel);
        if (changed == 0)
        {
            await transaction.CommitAsync(cancel);
            return false;
        }

        var existing = await context.SunrisePlayerSettings.Where(value => value.UserId == userId).ToListAsync(cancel);
        var incoming = values.ToDictionary(value => value.Setting, value => value.Value);
        foreach (var value in existing)
        {
            if (incoming.Remove(value.Setting, out var updated))
                value.Value = updated;
            else
                context.SunrisePlayerSettings.Remove(value);
        }

        foreach (var (setting, value) in incoming)
            context.SunrisePlayerSettings.Add(new SunrisePlayerSetting { UserId = userId, Setting = setting, Value = value });

        await context.SaveChangesAsync(cancel);
        await transaction.CommitAsync(cancel);
        return true;
    }

    // Если другой сервер уже обновил снимок, не продлеваем срок чужих значений.
    public async Task<bool> TouchPlayerSettingsAsync(Guid userId, DateTime previousUtc, DateTime seenUtc, CancellationToken cancel = default)
    {
        if (previousUtc.Kind != DateTimeKind.Utc || seenUtc.Kind != DateTimeKind.Utc || seenUtc <= previousUtc)
            throw new ArgumentException("Expected increasing UTC timestamps.", nameof(seenUtc));

        await using var db = await GetDb(cancel);
        return await db.DbContext.SunrisePlayerSettingsSnapshots
            .Where(snapshot => snapshot.UserId == userId && snapshot.LastSeenUtc == previousUtc)
            .ExecuteUpdateAsync(setters => setters.SetProperty(snapshot => snapshot.LastSeenUtc, seenUtc), cancel) == 1;
    }

    public async Task<PlayerSettingsSnapshotData?> GetPlayerSettingsAsync(Guid userId, CancellationToken cancel = default)
    {
        await using var db = await GetDb(cancel);
        var snapshot = await db.DbContext.SunrisePlayerSettingsSnapshots.AsNoTracking()
            .Include(snapshot => snapshot.Values).SingleOrDefaultAsync(snapshot => snapshot.UserId == userId, cancel);
        return snapshot == null ? null : new PlayerSettingsSnapshotData(snapshot.UserId,
            NormalizeDatabaseTime(snapshot.LastSeenUtc),
            snapshot.Values.Select(value => new PlayerSettingValue(value.Setting, value.Value)).ToArray());
    }

    /// <summary>
    /// Группировка выполняется в БД: сервер получает только счётчики, а не все снимки игроков.
    /// </summary>
    public async Task<List<SettingsPopulationData>> GetSettingsPopulationsAsync(DateTime activeSinceUtc, CancellationToken cancel = default)
    {
        if (activeSinceUtc.Kind != DateTimeKind.Utc)
            throw new ArgumentException("Population cutoff must be UTC.", nameof(activeSinceUtc));

        await using var db = await GetDb(cancel);
        var snapshots = db.DbContext.SunrisePlayerSettingsSnapshots.AsNoTracking();
        var players = await snapshots.CountAsync(cancel);
        var activePlayers = await snapshots.CountAsync(s => s.LastSeenUtc >= activeSinceUtc, cancel);
        // Один проход по значениям даёт оба среза с одинаковой границей активности.
        var counts = await db.DbContext.SunrisePlayerSettings.AsNoTracking()
            .GroupBy(value => new { value.Setting, value.Value })
            .Select(group => new
            {
                group.Key.Setting,
                group.Key.Value,
                Total = group.Count(),
                Active = group.Count(value => value.Snapshot.LastSeenUtc >= activeSinceUtc),
            })
            .ToListAsync(cancel);

        var result = new List<SettingsPopulationData>
        {
            new("all", players, counts.Select(c => new PlayerSettingCount(c.Setting, c.Value, c.Total)).ToList()),
            new("active_30d", activePlayers, counts.Where(c => c.Active > 0)
                .Select(c => new PlayerSettingCount(c.Setting, c.Value, c.Active)).ToList()),
        };
        return result;
    }
}
