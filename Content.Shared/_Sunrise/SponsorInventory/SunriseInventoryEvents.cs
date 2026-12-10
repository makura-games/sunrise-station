using Content.Sunrise.Interfaces.Shared;
using Robust.Shared.Serialization;

namespace Content.Shared._Sunrise.SponsorInventory;

/// <summary>
/// Клиентский ивент когда выбирается пет.
/// </summary>
[Serializable, NetSerializable]
public sealed class SunriseInventoryPetSelectedEvent(string? selectedPetSelection) : EntityEventArgs
{
    public string? SelectedPetSelection = selectedPetSelection;
}

/// <summary>
/// Клиенсткий ивент для запроса начальной информации для инвентаря.
/// </summary>
[Serializable, NetSerializable]
public sealed class SunriseInventoryInitialDataRequestEvent : EntityEventArgs
{
}

/// <summary>
/// Каталог, записи владения игрока. Отправляется по запросу клиента и при смене версии каталога.
/// </summary>
/// <param name="data">Данные сайта или null, если инвентарь недоступен и владение неизвестно.</param>
/// <param name="serverUtcNow">Часы сервера в UTC: по ним клиент сверяет сроки записей.</param>
[Serializable, NetSerializable]
public sealed class SunriseInventoryInitialDataEvent(
    SponsorInventoryInitialData? data,
    Dictionary<int, SunriseInventoryProfile> profiles,
    DateTime serverUtcNow) : EntityEventArgs
{
    public SponsorInventoryInitialData? Data = data;
    public Dictionary<int, SunriseInventoryProfile> Profiles = profiles;
    public DateTime ServerUtcNow = serverUtcNow;
}

/// <summary>
/// Записи владения игрока изменились при прежней версии каталога.
/// </summary>
[Serializable, NetSerializable]
public sealed class SunriseInventoryEntriesChangedEvent(
    SponsorInventoryEntry[] entries,
    int sponsorTier,
    int balance,
    string revision,
    DateTime serverUtcNow) : EntityEventArgs
{
    public SponsorInventoryEntry[] Entries = entries;
    public int SponsorTier = sponsorTier;
    public int Balance = balance;
    public string Revision = revision;
    public DateTime ServerUtcNow = serverUtcNow;
}

/// <summary>
/// Клиентский ивент вызывающийся при сохранении спонсор предмета в слоте.
/// </summary>
[Serializable, NetSerializable]
public sealed class SunriseInventoryProfileChangedEvent(int slot, SunriseInventoryProfile profile) : EntityEventArgs
{
    public int Slot = slot;
    public SunriseInventoryProfile Profile = profile;
}

/// <summary>
/// Server response with the persisted sponsor inventory profile.
/// </summary>
[Serializable, NetSerializable]
public sealed class SunriseInventoryProfileSyncedEvent(int slot, SunriseInventoryProfile profile) : EntityEventArgs
{
    public int Slot = slot;
    public SunriseInventoryProfile Profile = profile;
}

/// <summary>
/// Запрос покупки ровно одного предмета или набора.
/// </summary>
/// <param name="idempotencyKey">
/// Ключ создаётся клиентом при открытии подтверждения покупки и не меняется при повторной отправке.
/// </param>
[Serializable, NetSerializable]
public sealed class SunriseInventoryPurchaseRequestEvent(
    string? itemId,
    string? packId,
    string idempotencyKey) : EntityEventArgs
{
    public string? ItemId = itemId;
    public string? PackId = packId;
    public string IdempotencyKey = idempotencyKey;
}

/// <summary>
/// Итог покупки: при успехе несёт только новые записи владения, баланс и ревизию.
/// </summary>
[Serializable, NetSerializable]
public sealed class SunriseInventoryPurchaseResultEvent(SponsorInventoryPurchaseResult result) : EntityEventArgs
{
    public SponsorInventoryPurchaseResult Result = result;
}
