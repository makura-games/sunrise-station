using Content.Shared._Sunrise.Combat;
using Content.Shared.Damage;
using Content.Shared.Mobs.Components;
using Content.Shared.Weapons.Melee.Events;

// ReSharper disable once CheckNamespace
namespace Content.Shared.Weapons.Melee;

public abstract partial class SharedMeleeWeaponSystem
{
    // Номер атаки и первая подтверждённая цель живут только до завершения этого удара.
    [Dependency] private SharedCombatActionSystem _combatActions = default!;

    private struct CombatHit
    {
        public long Id;
        public EntityUid? Target;
    }

    private void BeforeCombatDamage(MeleeHitEvent hit, EntityUid target, ref CombatHit attack, ref DamageSpecifier damage)
    {
        if (_netMan.IsClient || hit.SunriseFinisherTarget != null || hit.User == target
            || !HasComp<MobStateComponent>(target))
            return;

        if (attack.Target == null)
        {
            attack.Id = _combatActions.NextId();
            attack.Target = target;
        }

        var before = new SunriseBeforeMeleeDamageEvent(attack.Id, hit.User, target, hit.Weapon,
            hit.Direction != null, damage);
        RaiseLocalEvent(hit.User, ref before);
        damage = before.Damage;
    }

    private void FinishCombatHit(MeleeHitEvent hit, CombatHit attack = default)
    {
        if (_netMan.IsClient)
            return;

        var target = hit.SunriseFinisherTarget ?? attack.Target;
        SunriseCombatAction action;
        if (hit.SunriseFinisherTarget != null)
            action = SunriseCombatAction.Finisher;
        else if (hit.Handled)
            return;
        else if (attack.Target != null)
            action = hit.Weapon == hit.User ? SunriseCombatAction.UnarmedHit : SunriseCombatAction.WeaponHit;
        else if (hit.HitEntities.Count == 0)
            action = SunriseCombatAction.Miss;
        else
            return;

        _combatActions.ResolveAction(new(attack.Id == 0 ? _combatActions.NextId() : attack.Id,
            hit.User, target, action, hit.Weapon, hit.Direction != null));
    }
}
