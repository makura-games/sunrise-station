using Content.Shared.Defects.Components;
using Content.Shared.Weapons.Ranged.Components;

namespace Content.Server.Cargo.Systems;

public sealed partial class PricingSystem
{
    private const double WeaponDefectDiscount = 0.15;
    private const double MinimumWeaponPriceMultiplier = 0.25;

    private double ApplyWeaponDefectDiscount(EntityUid uid, double price)
    {
        if (!HasComp<GunComponent>(uid))
            return price;

        var defects = 0;
        foreach (var component in AllComps(uid))
        {
            if (component is DefectComponent)
                defects++;
        }

        return price * Math.Max(MinimumWeaponPriceMultiplier, 1 - defects * WeaponDefectDiscount);
    }
}
