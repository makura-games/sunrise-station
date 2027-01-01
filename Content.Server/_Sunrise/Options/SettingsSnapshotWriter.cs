using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Content.Server.Database;

namespace Content.Server._Sunrise.Options;

/// <summary>
/// Сохраняет снимки настроек по одному, чтобы массовый вход игроков не занимал все соединения с БД.
/// Неудачная запись не повторяется: клиент пришлёт снимок заново при следующем входе.
/// </summary>
public sealed class SettingsSnapshotWriter(IServerDbManager database, ISawmill log)
{
    private readonly Dictionary<Guid, Snapshot> _pending = new();
    private bool _running;

    /// <summary>
    /// Ставит снимок в очередь, заменяя ещё не записанный снимок того же игрока.
    /// </summary>
    public void Enqueue(Guid userId, Dictionary<string, string> values, CancellationToken cancel)
    {
        _pending[userId] = new Snapshot(DateTime.UtcNow, values);
        if (!_running)
            _ = WritePendingAsync(cancel);
    }

    public void Clear() => _pending.Clear();

    private async Task WritePendingAsync(CancellationToken cancel)
    {
        _running = true;
        try
        {
            while (_pending.Count > 0 && !cancel.IsCancellationRequested)
            {
                var (userId, snapshot) = _pending.First();
                _pending.Remove(userId);

                try
                {
                    await database.SavePlayerSettingsAsync(userId, snapshot.SeenUtc, snapshot.Values, cancel);
                }
                catch (OperationCanceledException) when (cancel.IsCancellationRequested)
                {
                    return;
                }
                catch (Exception e)
                {
                    log.Warning($"Failed to save player settings: {e}");
                }
            }
        }
        finally
        {
            _running = false;
        }
    }

    private sealed record Snapshot(DateTime SeenUtc, Dictionary<string, string> Values);
}
