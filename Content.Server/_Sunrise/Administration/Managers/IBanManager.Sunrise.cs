using System.Threading.Tasks;
using Content.Server.Database;
using Robust.Shared.Player;

#pragma warning disable IDE0130 // Namespace does not match folder structure
namespace Content.Server.Administration.Managers;

public partial interface IBanManager
{
    Task PardonBan(ICommonSession? admin, int banId, BanDef ban);

    /// <summary>
    /// Известна ли серверу категория нарушения с таким идентификатором.
    /// </summary>
    /// <param name="selectableOnly">Принимать только категории, доступные для ручного выбора.</param>
    bool IsKnownViolationCategory(string? category, bool selectableOnly = false);

    /// <summary>
    /// Непустой ли список и известны ли серверу все категории в нём.
    /// </summary>
    /// <param name="selectableOnly">Принимать только категории, доступные для ручного выбора.</param>
    bool AreKnownViolationCategories(IReadOnlyCollection<string>? categories, bool selectableOnly = false);

    /// <summary>
    /// Записывает справочник категорий нарушения из прототипов в игровую БД. Вызывается при старте сервера.
    /// </summary>
    Task<bool> SyncViolationCategoriesAsync();
    event EventHandler<ServerBanIssuedEvent>? ServerBanIssued;
    event EventHandler<ServerBanPardonedEvent>? ServerBanPardoned;
    event EventHandler<PlayerKickingForBanEvent>? PlayerKickingForBan;
}
