using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.FixedPoint;
using Content.Shared.Item;

// ReSharper disable once CheckNamespace
namespace Content.Shared.Weapons.Melee;

public abstract partial class SharedMeleeWeaponSystem
{
    [Dependency] private EntityQuery<ItemComponent> _itemQuery = default!;

    /// <summary>
    /// Проверяет, блокируется ли атака ближнего боя порогом силы <see cref="DamageableComponent.MeleeForceThreshold"/>.
    /// Для предметов блокируются удары строго меньше порога, для рук и врождённых атак — меньше или равные порогу.
    /// </summary>
    public bool IsBlockedByMeleeForceThreshold(
        EntityUid target,
        EntityUid meleeUid,
        DamageSpecifier damage,
        DamageableComponent? damageable = null)
    {
        if (damageable == null && !_damageQuery.TryGetComponent(target, out damageable))
            return false;

        if (damageable.MeleeForceThreshold <= FixedPoint2.Zero)
            return false;

        var positiveTotal = FixedPoint2.Zero;
        foreach (var value in damage.DamageDict.Values)
        {
            if (value > FixedPoint2.Zero)
                positiveTotal += value;
        }

        if (positiveTotal <= FixedPoint2.Zero)
            return false;

        return _itemQuery.HasComponent(meleeUid)
            ? positiveTotal < damageable.MeleeForceThreshold
            : positiveTotal <= damageable.MeleeForceThreshold;
    }
}
