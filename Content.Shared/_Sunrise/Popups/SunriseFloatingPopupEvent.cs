using Content.Shared.Damage.Prototypes;
using Content.Shared.FixedPoint;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._Sunrise.Popups;

/// <summary>
/// Одна строка числовой плашки. Знак суммы уже соответствует отображению; тип урона сохраняется для запасного оформления.
/// </summary>
[Serializable, NetSerializable]
public readonly record struct SunriseFloatingPopupEntry(
    ProtoId<SunriseFloatingPopupStylePrototype> Style,
    FixedPoint2 Amount,
    ProtoId<DamageTypePrototype>? DamageType = null);

/// <summary>
/// Группа плашек одного события с общим источником и временем появления на клиенте.
/// </summary>
[Serializable, NetSerializable]
public sealed class SunriseFloatingPopupEvent(
    NetEntity source,
    SunriseFloatingPopupEntry[] entries,
    MapCoordinates? fallbackPosition = null,
    uint? damageStartTick = null) : EntityEventArgs
{
    // Вместе с целью определяет одну обновляемую плашку. Без тика сообщение самостоятельное.
    public readonly uint? DamageStartTick = damageStartTick;
    public readonly NetEntity Source = source;
    public readonly SunriseFloatingPopupEntry[] Entries = entries;
    public readonly MapCoordinates? FallbackPosition = fallbackPosition;
}
