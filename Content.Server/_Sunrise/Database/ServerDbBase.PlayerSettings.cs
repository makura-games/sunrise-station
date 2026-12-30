using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;

namespace Content.Server.Database;

public abstract partial class ServerDbBase
{
    /// <summary>
    /// Атомарно заменяет снимок, не позволяя запоздавшей записи перезаписать более свежие данные.
    /// </summary>
    /// <param name="values">Только настройки, отличающиеся от значений по умолчанию.</param>
    public async Task SavePlayerSettingsAsync(Guid userId, DateTime seenUtc, IReadOnlyDictionary<string, string> values, CancellationToken cancel = default)
    {
        await using var db = await GetDb(cancel);
        var context = db.DbContext;
        await using var transaction = await context.Database.BeginTransactionAsync(cancel);

        // ON CONFLICT поддерживается обоими движками и блокирует строку на время транзакции.
        var changed = await context.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO sunrise_player_settings_snapshot (user_id, last_seen_utc)
            VALUES ({userId}, {seenUtc})
            ON CONFLICT (user_id) DO UPDATE SET last_seen_utc = EXCLUDED.last_seen_utc
            WHERE sunrise_player_settings_snapshot.last_seen_utc < EXCLUDED.last_seen_utc
            """, cancel);
        if (changed == 0)
            return;

        var incoming = new Dictionary<string, string>(values);
        var existing = await context.SunrisePlayerSettings.Where(value => value.UserId == userId).ToListAsync(cancel);
        foreach (var value in existing)
        {
            if (incoming.Remove(value.Setting, out var updated))
                value.Value = updated;
            else
                context.SunrisePlayerSettings.Remove(value);
        }

        foreach (var (setting, value) in incoming)
        {
            context.SunrisePlayerSettings.Add(new SunrisePlayerSetting { UserId = userId, Setting = setting, Value = value });
        }

        await context.SaveChangesAsync(cancel);
        await transaction.CommitAsync(cancel);
    }

    /// <summary>
    /// Удаляет снимки игроков, которых не было с указанного времени. Значения удаляются каскадно.
    /// </summary>
    public async Task<int> DeletePlayerSettingsBeforeAsync(DateTime cutoffUtc, CancellationToken cancel = default)
    {
        await using var db = await GetDb(cancel);
        return await db.DbContext.SunrisePlayerSettingsSnapshots
            .Where(snapshot => snapshot.LastSeenUtc < cutoffUtc)
            .ExecuteDeleteAsync(cancel);
    }

    /// <summary>
    /// Считает настройки, отличающиеся от значений по умолчанию, среди всех игроков и среди активных.
    /// Группировка выполняется в БД: сервер получает только счётчики.
    /// </summary>
    public async Task<PlayerSettingsStatistics> GetPlayerSettingsStatisticsAsync(DateTime activeSinceUtc, CancellationToken cancel = default)
    {
        await using var db = await GetDb(cancel);
        var snapshots = db.DbContext.SunrisePlayerSettingsSnapshots.AsNoTracking();
        var players = await snapshots.CountAsync(cancel);
        var activePlayers = await snapshots.CountAsync(snapshot => snapshot.LastSeenUtc >= activeSinceUtc, cancel);

        // Явный Join даёт один проход: через навигацию EF строит подзапрос для каждой группы.
        var counts = await db.DbContext.SunrisePlayerSettings.AsNoTracking()
            .Join(snapshots,
                value => value.UserId,
                snapshot => snapshot.UserId,
                (value, snapshot) => new { value.Setting, value.Value, snapshot.LastSeenUtc })
            .GroupBy(row => new { row.Setting, row.Value })
            .Select(group => new PlayerSettingCount(
                group.Key.Setting,
                group.Key.Value,
                group.Count(),
                group.Count(row => row.LastSeenUtc >= activeSinceUtc)))
            .ToListAsync(cancel);

        return new PlayerSettingsStatistics(players, activePlayers, counts);
    }
}
