using Content.Shared._Sunrise.FactionWorkshop;
using Content.Shared.DoAfter;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._Sunrise.ItemEnchant;

[Serializable, NetSerializable]
public sealed partial class ItemEnchantDoAfterEvent : SimpleDoAfterEvent;

/// <summary>
/// Отправляется на предмет после наложения чар.
/// </summary>
[ByRefEvent]
public readonly record struct ItemEnchantedEvent(EntityUid User, string EnchantId);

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
