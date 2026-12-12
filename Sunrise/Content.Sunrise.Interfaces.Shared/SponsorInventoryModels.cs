using System.Text.Json.Serialization;
using Robust.Shared.Serialization;

namespace Content.Sunrise.Interfaces.Shared;

/// <summary>
/// Вид предмета каталога: определяет, прототип какого типа записан в <see cref="SponsorInventoryItemInfo.Prototype"/>.
/// </summary>
[Serializable, NetSerializable]
public enum SponsorInventoryItemKind : byte
{
    Equipment,
    Species,
    Marking,
    Voice,
    GhostTheme,
    Pet,
}

[Serializable, NetSerializable]
public enum SponsorInventoryRarity : byte
{
    Standard,
    Rare,
    Mythic,
    Legendary,
}

[Serializable, NetSerializable]
public enum SponsorInventoryEntrySource : byte
{
    Purchase,
    Subscription,
    BattlePass,
    Compensation,
    Manual,
}

[Serializable, NetSerializable]
public enum SponsorInventoryOwnershipType : byte
{
    Permanent,
    UntilDate,
    Subscription,
}

[Serializable, NetSerializable]
public enum SponsorInventoryEntryStatus : byte
{
    Active,
    Suspended,
    Expired,
    Revoked,
}

[Serializable, NetSerializable]
public enum SponsorInventoryEntryScope : byte
{
    Projects,
    Network,
}

/// <summary>
/// Код ошибки покупки. Первая группа приходит от сайта, вторая выставляется игрой.
/// </summary>
[Serializable, NetSerializable]
public enum SponsorInventoryPurchaseError : byte
{
    None,

    UnknownItem,
    UnknownPack,
    ItemNotPurchasable,
    AlreadyOwned,
    InsufficientBalance,
    IdempotencyConflict,
    InvalidRequest,

    /// <summary>
    /// Ответ не получен, исход попытки неизвестен: система повторит запрос с тем же ключом.
    /// </summary>
    Timeout,

    /// <summary>
    /// Повторы исчерпаны, исход покупки будет уточнён при следующем обновлении инвентаря.
    /// </summary>
    OutcomeUnknown,

    Busy,
    RateLimited,
    Unavailable,
    Unknown,
}

/// <summary>
/// Ограничения использования предмета спонсорского инвентаря выбранной профессией.
/// </summary>
[Serializable, NetSerializable]
public sealed class SponsorInventoryUsageInfo
{
    /// <summary>
    /// Профессии, которым разрешено использовать предмет.
    /// Объединяются с <see cref="Departments"/> по OR.
    /// </summary>
    public string[] Jobs { get; set; } = [];

    /// <summary>
    /// Отделы, профессиям которых разрешено использовать предмет.
    /// Если профессии и отделы не заданы, предмет разрешён всем профессиям вне исключений.
    /// </summary>
    public string[] Departments { get; set; } = [];

    /// <summary>
    /// Профессии, которым запрещено использовать предмет независимо от разрешающих условий.
    /// </summary>
    public string[] ExcludeJobs { get; set; } = [];
}

/// <summary>
/// Элемент каталога спонсорского инвентаря.
/// </summary>
[Serializable, NetSerializable]
public sealed class SponsorInventoryItemInfo
{
    public string Id { get; set; } = string.Empty;

    public SponsorInventoryItemKind Kind { get; set; }

    /// <summary>
    /// Идентификатор прототипа, тип которого задаёт <see cref="Kind"/>.
    /// </summary>
    public string Prototype { get; set; } = string.Empty;

    public SponsorInventoryRarity Rarity { get; set; }

    public bool Network { get; set; }

    /// <summary>
    /// Название с сайта; при null игра берёт название прототипа.
    /// </summary>
    public string? Name { get; set; }

    public string? Description { get; set; }

    /// <summary>
    /// Ограничения использования предмета выбранной профессией. Не влияют на покупку.
    /// </summary>
    public SponsorInventoryUsageInfo Usage { get; set; } = new();

    public bool Purchasable { get; set; }

    public int Price { get; set; }

    /// <summary>
    /// Поле для интерфейса: доступность определяют только записи владения.
    /// </summary>
    public int[] IncludedInTiers { get; set; } = [];
}

/// <summary>
/// Набор предметов каталога, покупаемый одной операцией.
/// </summary>
[Serializable, NetSerializable]
public sealed class SponsorInventoryPackInfo
{
    public string Id { get; set; } = string.Empty;

    public string? Name { get; set; }

    public string? Description { get; set; }

    public string? PreviewItemId { get; set; }

    public string[] ItemIds { get; set; } = [];

    public int Price { get; set; }
}

/// <summary>
/// Запись владения предметом.
/// </summary>
[Serializable, NetSerializable]
public sealed class SponsorInventoryEntry
{
    public string Id { get; set; } = string.Empty;

    public string ItemId { get; set; } = string.Empty;

    public SponsorInventoryEntrySource Source { get; set; }

    public SponsorInventoryOwnershipType OwnershipType { get; set; }

    public SponsorInventoryEntryStatus Status { get; set; }

    public SponsorInventoryEntryScope Scope { get; set; }

    /// <summary>
    /// Момент истечения в UTC или null для бессрочной записи.
    /// </summary>
    public DateTime? ExpiresAt { get; set; }

    public string? GrantCode { get; set; }

    /// <summary>
    /// Момент выдачи в UTC.
    /// </summary>
    public DateTime GrantedAt { get; set; }

    /// <summary>
    /// Запись приостановил игровой сервер из-за требования наигранного времени, а не сайт. В договор с сайтом не входит.
    /// </summary>
    public bool PlaytimeLocked { get; set; }
}

/// <summary>
/// Каталог и записи владения игрока, полученные одним ответом сайта.
/// </summary>
[Serializable, NetSerializable]
public sealed class SponsorInventoryInitialData
{
    public string CatalogVersion { get; set; } = string.Empty;

    public SponsorInventoryItemInfo[] Items { get; set; } = [];

    public SponsorInventoryPackInfo[] Packs { get; set; } = [];

    public SponsorInventoryEntry[] Entries { get; set; } = [];

    public int SponsorTier { get; set; }

    public int Balance { get; set; }

    public string Revision { get; set; } = string.Empty;
}

/// <summary>
/// Запрос покупки одного предмета или одного набора.
/// </summary>
[Serializable, NetSerializable]
public sealed class SponsorInventoryPurchaseRequest
{
    [JsonPropertyName("itemId")]
    public string? ItemId { get; set; }

    [JsonPropertyName("packId")]
    public string? PackId { get; set; }

    /// <summary>
    /// Ключ идемпотентности: один на попытку покупки, повторы идут с тем же значением.
    /// </summary>
    [JsonPropertyName("idempotencyKey")]
    public string IdempotencyKey { get; set; } = string.Empty;
}

/// <summary>
/// Результат покупки: при успехе содержит только новые записи владения.
/// </summary>
[Serializable, NetSerializable]
public sealed class SponsorInventoryPurchaseResult
{
    public bool Success { get; set; }

    public SponsorInventoryEntry[] Entries { get; set; } = [];

    public string? OperationId { get; set; }

    public int? Balance { get; set; }

    public string? Revision { get; set; }

    public SponsorInventoryPurchaseError Error { get; set; }

    public static SponsorInventoryPurchaseResult Failed(SponsorInventoryPurchaseError error)
    {
        return new SponsorInventoryPurchaseResult { Error = error };
    }
}

/// <summary>
/// Данные аккаунта игрока, приходящие вместе с записями владения.
/// </summary>
public readonly record struct SponsorInventoryAccount(int SponsorTier, int Balance, string Revision);
