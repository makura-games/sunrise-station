using Content.Shared.Damage;

namespace Content.Shared._Sunrise.Weapons.Melee.Events;

/// <summary>
/// Позволяет цели изменить или отменить урон конкретного попадания ближнего боя до применения сопротивлений.
/// </summary>
[ByRefEvent]
public record struct SunriseMeleeDamageEvent(EntityUid User, EntityUid Weapon, DamageSpecifier Damage, bool Cancelled = false);
