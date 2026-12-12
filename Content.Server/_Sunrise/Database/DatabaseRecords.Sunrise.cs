#pragma warning disable IDE0130 // Пространство имён совпадает с расширяемым классом
namespace Content.Server.Database;

public sealed partial record BanNoteRecord
{
    public string[] ViolationCategories { get; init; } = [];
}

/// <summary>
/// Строка справочника категорий нарушения в таблице <c>ban_violation_category</c>.
/// </summary>
public sealed record BanViolationCategoryRecord(string Id, string Title, int SortOrder, bool Selectable);
