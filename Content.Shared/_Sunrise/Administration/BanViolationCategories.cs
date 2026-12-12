using System.Diagnostics.CodeAnalysis;
using System.Linq;
using Robust.Shared.Prototypes;

namespace Content.Shared._Sunrise.Administration;

public static class BanViolationCategories
{
    /// <summary>
    /// Размер колонки <c>ban.violation_category</c>.
    /// </summary>
    public const int MaxIdLength = 64;

    public static readonly ProtoId<BanViolationCategoryPrototype> Other = "other";
    public static readonly ProtoId<BanViolationCategoryPrototype> Automatic = "automatic";

    public static bool TryGet(
        IPrototypeManager prototypes,
        [NotNullWhen(true)] string? id,
        [NotNullWhen(true)] out BanViolationCategoryPrototype? category)
    {
        category = null;
        return !string.IsNullOrWhiteSpace(id)
               && id.Length <= MaxIdLength
               && prototypes.TryIndex(id, out category);
    }

    public static IEnumerable<BanViolationCategoryPrototype> GetSelectable(IPrototypeManager prototypes)
    {
        return prototypes.EnumeratePrototypes<BanViolationCategoryPrototype>()
            .Where(category => category.Selectable && category.ID.Length <= MaxIdLength)
            .OrderBy(category => category.Order)
            .ThenBy(category => category.ID, StringComparer.Ordinal);
    }

    /// <summary>
    /// Название категории; для идентификатора без прототипа возвращается сам идентификатор,
    /// потому что бан мог быть выдан внешним сервисом с другим набором категорий.
    /// </summary>
    public static string GetName(IPrototypeManager prototypes, ILocalizationManager localization, string id)
    {
        return prototypes.TryIndex<BanViolationCategoryPrototype>(id, out var category)
            ? localization.GetString(category.Name)
            : id;
    }

    /// <summary>
    /// Названия категорий через запятую, в порядке выбора.
    /// </summary>
    public static string GetNames(
        IPrototypeManager prototypes,
        ILocalizationManager localization,
        IEnumerable<string> ids)
    {
        return string.Join(", ", ids.Select(id => GetName(prototypes, localization, id)));
    }
}
