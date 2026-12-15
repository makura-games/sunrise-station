using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;

#pragma warning disable IDE0130 // Пространство имён совпадает с расширяемым классом
namespace Content.Server.Database;

public abstract partial class ServerDbBase
{
    // Порядок строк — порядок выбора: первой идёт категория, которую админ отметил первой.
    protected static string[] GetSunriseViolationCategories(Ban ban)
    {
        return ban.Categories?
            .OrderBy(category => category.Id)
            .Select(category => category.ViolationCategory)
            .ToArray() ?? [];
    }

    protected static List<BanCategory> MakeSunriseBanCategories(BanDef ban)
    {
        return ban.ViolationCategories
            .Select(category => new BanCategory { ViolationCategory = category })
            .ToList();
    }

    public async Task SyncBanViolationCategoriesAsync(
        IReadOnlyCollection<BanViolationCategoryRecord> categories,
        CancellationToken cancel = default)
    {
        await using var db = await GetDb(cancel);

        var stale = await db.DbContext.BanViolationCategories.ToDictionaryAsync(row => row.Id, cancel);
        foreach (var category in categories)
        {
            if (!stale.Remove(category.Id, out var row))
            {
                row = new BanViolationCategory { Id = category.Id };
                db.DbContext.BanViolationCategories.Add(row);
            }

            row.Title = category.Title;
            row.SortOrder = category.SortOrder;
            row.Selectable = category.Selectable;
        }

        db.DbContext.BanViolationCategories.RemoveRange(stale.Values);
        await db.DbContext.SaveChangesAsync(cancel);
    }

    public async Task<List<BanViolationCategoryRecord>> GetBanViolationCategoriesAsync(CancellationToken cancel = default)
    {
        await using var db = await GetDb(cancel);

        return await db.DbContext.BanViolationCategories
            .AsNoTracking()
            .OrderBy(row => row.SortOrder)
            .ThenBy(row => row.Id)
            .Select(row => new BanViolationCategoryRecord(row.Id, row.Title, row.SortOrder, row.Selectable))
            .ToListAsync(cancel);
    }
}
