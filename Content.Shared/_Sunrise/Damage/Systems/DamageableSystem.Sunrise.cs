using Content.Shared.Damage.Components;
using Content.Shared.Damage.Prototypes;
using Content.Shared.FixedPoint;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Shared.Damage.Systems;

/// <summary>
/// Расширение системы урона для применения случайного разброса с учётом чёрного списка типов урона.
/// </summary>
public sealed partial class DamageableSystem
{
    private static readonly HashSet<ProtoId<DamageTypePrototype>> VarianceDamageBlacklist =
    [
        "Asphyxiation",
        "Bloodloss",
        "Poison",
        "Radiation",
    ];

    private DamageSpecifier ApplyDamageVariance(
        Entity<DamageableComponent?> ent,
        DamageSpecifier damage,
        bool ignoreVariance)
    {
        if (ignoreVariance)
            return damage;

        var varianceMultiplier = 1f;
        if (damage.GetTotal() != FixedPoint2.Zero)
        {
            var min = 1f - NegativeVariance;
            var max = 1f + PositiveVariance;
            varianceMultiplier = _random.NextFloatForEntity(ent, min, max);
        }

        var variedDamage = new DamageSpecifier();
        foreach (var (type, amount) in damage.DamageDict)
        {
            variedDamage.DamageDict[type] = VarianceDamageBlacklist.Contains(type)
                ? amount
                : amount * varianceMultiplier;
        }

        return variedDamage;
    }
}
