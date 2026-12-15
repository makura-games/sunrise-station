using System.Diagnostics.CodeAnalysis;
using Robust.Shared.Network;

namespace Content.Sunrise.Interfaces.Shared;

/// <summary>
/// Источник каталога и снимков владения спонсорского инвентаря.
/// Работает только в паре с приватной сборкой
/// </summary>
/// <remarks>
/// Привилегии <see cref="ISharedSponsorsManager"/>, зависящие от владения, реализация собирает из этого же снимка:
/// <see cref="ISharedSponsorsManager.TryGetPrototypes"/> и <see cref="ISharedSponsorsManager.GetClientPrototypes"/> —
/// доступные прототипы видов Species, Marking и Voice плюс <see cref="SponsorInfo"/>,
/// <see cref="ISharedSponsorsManager.TryGetGhostThemes"/> — вид GhostTheme,
/// <see cref="ISharedSponsorsManager.TryGetPets"/> — вид Pet.
/// Списки берутся через <see cref="SponsorInventoryOwnership.AddAvailablePrototypes"/> при каждом вызове,
/// иначе истёкшая по времени владения запись продолжит действовать.
/// </remarks>
public interface ISponsorInventoryManager
{
    /// <summary>
    /// Последний известный каталог проекта или <see cref="SponsorInventoryCatalog.Empty"/>.
    /// Пересобирается только при смене версии каталога.
    /// </summary>
    SponsorInventoryCatalog Catalog { get; }

    /// <summary>
    /// Возвращает снимок владения игрока. false означает, что данные сайта не получены и владение неизвестно.
    /// </summary>
    bool TryGetOwnership(NetUserId userId, [NotNullWhen(true)] out SponsorInventoryOwnership? ownership);
}

/// <summary>
/// Серверная часть: загрузка данных с сайта и покупки. Раскладки сюда не входят, их хранит игровая система.
/// </summary>
public interface IServerSponsorInventoryManager : ISponsorInventoryManager
{
    /// <summary>
    /// Вызывается когда изменяется статус владения, каталог или данные аккаунта игрока: первая загрузка, уведомление сайта
    /// об изменении инвентаря, смена версии каталога.
    /// </summary>
    event Action<NetUserId>? InventoryChanged;

    /// <summary>
    /// Возвращает тир, баланс и ревизию инвентаря игрока из того же ответа сайта, что и снимок владения.
    /// </summary>
    bool TryGetAccount(NetUserId userId, out SponsorInventoryAccount account);

    /// <summary>
    /// Перечитывает данные игрока с сайта. Возвращает false, если сайт недоступен и снимка по-прежнему нет.
    /// Об изменениях сообщает через <see cref="InventoryChanged"/>.
    /// </summary>
    ValueTask<bool> RefreshAsync(NetUserId userId, CancellationToken cancel);

    /// <summary>
    /// Отправляет одну попытку покупки. При успехе реализация сама дополняет свой снимок новыми записями,
    /// балансом и ревизией.
    /// </summary>
    /// <remarks>
    /// Если ответ не получен или не разобран, возвращается <see cref="SponsorInventoryPurchaseError.Timeout"/>:
    /// система повторит запрос с тем же ключом идемпотентности. Таймаут HTTP-клиента реализации не должен
    /// быть меньше CVar sponsor.inventory_purchase_timeout, иначе повторы начнутся раньше расчётного срока.
    /// </remarks>
    ValueTask<SponsorInventoryPurchaseResult> PurchaseAsync(
        NetUserId userId,
        SponsorInventoryPurchaseRequest request,
        CancellationToken cancel);
}

/// <summary>
/// Клиентская часть: снимок локального игрока приходит от сервера сетевым событием,
/// и клиентская система инвентаря передаёт его сюда.
/// </summary>
public interface IClientSponsorInventoryManager : ISponsorInventoryManager
{
    /// <summary>
    /// Принимает актуальный каталог и снимок владения локального игрока; null означает, что данных нет.
    /// </summary>
    void SetLocalInventory(SponsorInventoryCatalog catalog, SponsorInventoryOwnership? ownership);

    /// <summary>
    /// Наигранное и требуемое время, если сервер сообщил, что в этой сессии требование не выполнено; иначе null.
    /// </summary>
    SponsorPlaytimeProgress? PlaytimeProgress { get; }
}

/// <summary>
/// Сколько часов игрок наиграл и сколько нужно, чтобы открылись записи по подписке.
/// </summary>
public readonly record struct SponsorPlaytimeProgress(int CurrentHours, int RequiredHours);
