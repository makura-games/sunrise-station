#pragma warning disable IDE0130 // Пространство имён совпадает с расширяемым классом
namespace Content.Shared.Administration.BanList;

public partial record SharedBan
{
    public string[] ViolationCategories { get; init; } = [];
}
