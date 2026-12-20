using Content.Shared._Sunrise.ClockworkCult.Arsenal.Components;
using Content.Shared.Body.Components;
using Content.Shared.Body.Systems;
using Content.Shared.EntityEffects;
using Content.Shared.Humanoid;
using Content.Shared.Silicons.Laws.Components;
using Content.Shared.Weapons.Melee.Events;

namespace Content.Shared._Sunrise.ClockworkCult.Arsenal;

public sealed partial class ClockworkArsenalSystem
{
    [Dependency] private BloodstreamSystem _blood = default!;
    [Dependency] private SharedEntityEffectsSystem _effects = default!;
    [Dependency] private EntityQuery<BloodstreamComponent> _bloodQuery = default!;
    [Dependency] private EntityQuery<SiliconLawBoundComponent> _siliconQuery = default!;

    private bool IsOrganic(EntityUid target)
    {
        return !_borgQuery.HasComp(target) && !_siliconQuery.HasComp(target) && _bloodQuery.HasComp(target);
    }

    private void OnBloodshed(Entity<ClockworkBloodshedComponent> sword, ref MeleeHitEvent args)
    {
        if (args.Handled || !args.IsHit || _net.IsClient)
            return;

        foreach (var target in args.HitEntities)
        {
            if (TryBloodshed(sword.AsNullable(), args.User, target))
                break;
        }
    }

    public bool CanBloodshed(Entity<ClockworkBloodshedComponent?> sword, EntityUid user, EntityUid target, bool quiet = false)
    {
        return Resolve(sword, ref sword.Comp, false) && sword.Comp.Bleed > 0 &&
               _activeEnchantQuery.TryComp(sword, out var active) && active.RemainingCharges > 0 &&
               _cultistQuery.HasComp(user) && !_cultistQuery.HasComp(target) &&
               HasComp<HumanoidProfileComponent>(target) && _mobStateQuery.HasComp(target) &&
               IsOrganic(target) && _bloodQuery.TryComp(target, out var blood) &&
               blood.BleedAmount < blood.MaxBleedAmount && _blood.GetBloodLevel((target, blood)) > 0;
    }

    public bool TryBloodshed(Entity<ClockworkBloodshedComponent?> sword, EntityUid user, EntityUid target)
    {
        if (!CanBloodshed(sword, user, target) || !Resolve(sword, ref sword.Comp) ||
            !_bloodQuery.TryComp(target, out var blood) || !_activeEnchantQuery.TryComp(sword, out var active))
            return false;

        var previous = blood.BleedAmount;
        if (!_blood.TryModifyBleedAmount((target, blood), sword.Comp.Bleed) || blood.BleedAmount <= previous)
            return false;

        _blood.TryBleedOut((target, blood), sword.Comp.BloodLoss);
        _effects.ApplyEffects(target, sword.Comp.Effects, 1f, user);
        _enchant.DeductCharge((sword.Owner, active), user: user);
        return true;
    }
}
