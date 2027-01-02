using Content.Shared.Damage;
using Content.Shared.Weapons.Ranged.Upgrades.Components;

// ReSharper disable once CheckNamespace
namespace Content.Shared.Weapons.Ranged.Upgrades.Components;

public sealed partial class GunUpgradeDamageComponent
{
    /// <summary>
    /// Коэффициенты урона для типов, уже присутствующих у снаряда.
    /// </summary>
    [DataField]
    public DamageSpecifier DamageMultiplier = new();
}
