using System.Linq;
using System.Threading.Tasks;
using Content.Server.Database;
using Content.Shared._Sunrise.Administration;
using Microsoft.EntityFrameworkCore;

#pragma warning disable IDE0130 // Пространство имён совпадает с расширяемым классом
namespace Content.Server.Administration.Managers;

public sealed partial class BanManager
{
    private const int ViolationCategorySyncAttempts = 2;

    /// <summary>
    /// Записывает справочник категорий из прототипов в игровую БД, откуда его читает сайт.
    /// </summary>
    /// <returns>false, если записать не удалось; причина уходит в журнал.</returns>
    public async Task<bool> SyncViolationCategoriesAsync()
    {
        var categories = _prototypeManager.EnumeratePrototypes<BanViolationCategoryPrototype>()
            .Where(category => category.ID.Length <= BanViolationCategories.MaxIdLength)
            .Select(category => new BanViolationCategoryRecord(
                category.ID,
                _localizationManager.GetString(category.Name),
                category.Order,
                category.Selectable))
            .ToArray();

        for (var attempt = 1; attempt <= ViolationCategorySyncAttempts; attempt++)
        {
            try
            {
                await _db.SyncBanViolationCategoriesAsync(categories);
                return true;
            }
            catch (DbUpdateException e) when (attempt < ViolationCategorySyncAttempts)
            {
                // Серверы одного проекта делят базу: соседний мог записать те же строки между чтением и записью.
                _sawmill.Debug("Ban violation category sync conflicted, retrying: {Message}", e.Message);
            }
            catch (Exception e)
            {
                _sawmill.Error("Failed to sync ban violation categories to the database: {Exception}", e);
                return false;
            }
        }

        return false;
    }

    // Сбой записи справочника не должен мешать старту сервера, поэтому результат не ожидается.
    private async void InitializeSunriseViolationCategories()
    {
        await SyncViolationCategoriesAsync();
    }

    public bool IsKnownViolationCategory(string? category, bool selectableOnly = false)
    {
        return BanViolationCategories.TryGet(_prototypeManager, category, out var prototype)
               && (!selectableOnly || prototype.Selectable);
    }

    public bool AreKnownViolationCategories(IReadOnlyCollection<string>? categories, bool selectableOnly = false)
    {
        if (categories == null || categories.Count == 0)
            return false;

        foreach (var category in categories)
        {
            if (!IsKnownViolationCategory(category, selectableOnly))
                return false;
        }

        return true;
    }

    private string[] ResolveSunriseViolationCategories(CreateBanInfo banInfo)
    {
        var categories = new List<string>(banInfo.ViolationCategories.Count);
        foreach (var category in banInfo.ViolationCategories)
        {
            if (categories.Contains(category))
                continue;

            if (IsKnownViolationCategory(category))
            {
                categories.Add(category);
                continue;
            }

            // Точки входа отклоняют неизвестную категорию сами; сюда она доходит только из кода, и бан терять нельзя.
            _sawmill.Warning("Unknown ban violation category {Category}, skipping it", category);
        }

        if (categories.Count == 0)
            categories.Add(BanViolationCategories.Other);

        return categories.ToArray();
    }
}
