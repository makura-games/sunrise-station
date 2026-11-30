using Content.Shared._Sunrise.FactionWorkshop;
using Robust.Shared.Prototypes;

namespace Content.Shared._Sunrise.ItemEnchant;

/// <summary>
/// Отправляется на предмет после наложения чар.
/// </summary>
[ByRefEvent]
public readonly record struct ItemEnchantedEvent(EntityUid User, ProtoId<ItemEnchantPrototype> EnchantId);

/// <summary>
/// Отправляется на предмет после снятия или истечения чар.
/// </summary>
[ByRefEvent]
public readonly record struct ItemDisenchantedEvent(EntityUid User);

/// <summary>
/// Запрашивает дополнительную политику доступа, не меняя состояние предмета.
/// </summary>
[ByRefEvent]
public record struct ItemEnchantAccessEvent(
    Entity<EnchantableItemComponent> Item, EntityUid? User, bool Quiet, bool Accessible, bool Cancelled = false);

/// <summary>
/// Позволяет потребителю настроенной фракции изменить стоимость чар.
/// </summary>
[ByRefEvent]
public record struct ItemEnchantCostEvent(ProtoId<SunriseFactionPrototype>? Faction, EntityUid? User, int Cost);
