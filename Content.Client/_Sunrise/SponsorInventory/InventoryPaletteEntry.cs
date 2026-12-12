using Content.Sunrise.Interfaces.Shared;

namespace Content.Client._Sunrise.SponsorInventory;

/// <summary>
/// Слой профиля, который меняет запись палитры.
/// </summary>
internal enum InventoryPaletteEntrySource : byte
{
    Loadout,
    Sponsor,
}

/// <summary>
/// Запись палитры: предмет лодаута или спонсорского инвентаря.
/// </summary>
/// <param name="Id">Стабильный идентификатор для UI, а не токен авторизации.</param>
/// <param name="Rarity">Редкость спонсорского предмета; у предметов лодаута её нет.</param>
/// <param name="OwnershipInfo">Разметка подсказки: редкость, область действия и записи владения спонсорского предмета.</param>
internal sealed record InventoryPaletteEntry(
    InventoryPaletteEntrySource Source,
    string Id,
    string Name,
    string IconPrototype,
    string Description,
    string Requirements,
    HashSet<string> TargetSlots,
    List<string> BagPrototypes,
    bool CanPlaceInBag,
    string? GroupId,
    string? GroupName,
    int GroupOrder,
    int GroupSelectedCount,
    int GroupMinLimit,
    int? GroupMaxLimit,
    string? LoadoutId,
    string? SponsorItemId,
    bool CanRemove,
    bool Enabled,
    bool Selected,
    SponsorInventoryRarity? Rarity = null,
    string? OwnershipInfo = null);
