using Content.Shared._Sunrise.Administration;

#pragma warning disable IDE0130 // Пространство имён совпадает с расширяемым классом
namespace Content.Server.Administration.Managers;

public abstract partial class CreateBanInfo
{
    internal readonly List<string> ViolationCategories = [];

    /// <summary>
    /// Добавляет категорию нарушения. Без категорий бан получает <see cref="BanViolationCategories.Other"/>.
    /// </summary>
    public CreateBanInfo WithViolationCategory(string? category)
    {
        if (!string.IsNullOrWhiteSpace(category))
            ViolationCategories.Add(category);

        return this;
    }

    /// <inheritdoc cref="WithViolationCategory"/>
    public CreateBanInfo WithViolationCategories(IEnumerable<string>? categories)
    {
        if (categories == null)
            return this;

        foreach (var category in categories)
        {
            WithViolationCategory(category);
        }

        return this;
    }
}
