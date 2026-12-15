#pragma warning disable IDE0130 // Пространство имён совпадает с расширяемым классом
namespace Content.Shared.Administration.Notes;

public sealed partial record SharedAdminNote
{
    /// <summary>
    /// Идентификаторы категорий нарушения; заданы только у банов.
    /// </summary>
    public string[] ViolationCategories { get; init; } = [];
}
