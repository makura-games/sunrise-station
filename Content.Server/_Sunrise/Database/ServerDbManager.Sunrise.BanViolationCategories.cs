using System.Threading;
using System.Threading.Tasks;

#pragma warning disable IDE0130 // Пространство имён совпадает с расширяемым классом
namespace Content.Server.Database;

public partial interface IServerDbManager
{
    /// <summary>
    /// Приводит таблицу <c>ban_violation_category</c> к переданному набору: добавляет, обновляет и удаляет строки.
    /// </summary>
    Task SyncBanViolationCategoriesAsync(
        IReadOnlyCollection<BanViolationCategoryRecord> categories,
        CancellationToken cancel = default);

    Task<List<BanViolationCategoryRecord>> GetBanViolationCategoriesAsync(CancellationToken cancel = default);
}

public sealed partial class ServerDbManager
{
    public Task SyncBanViolationCategoriesAsync(
        IReadOnlyCollection<BanViolationCategoryRecord> categories,
        CancellationToken cancel = default)
    {
        DbWriteOpsMetric.Inc();
        return RunDbCommand(() => _db.SyncBanViolationCategoriesAsync(categories, cancel));
    }

    public Task<List<BanViolationCategoryRecord>> GetBanViolationCategoriesAsync(CancellationToken cancel = default)
    {
        DbReadOpsMetric.Inc();
        return RunDbCommand(() => _db.GetBanViolationCategoriesAsync(cancel));
    }
}
