using Content.Shared._Sunrise.ClockworkCult.Arsenal.Components;
using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared.Damage;
using Content.Shared.Drugs;
using Content.Shared.Popups;
using Content.Shared.Silicons.Borgs.Components;
using Content.Shared.Throwing;
using Content.Shared.Weapons.Melee;
using Content.Shared.Weapons.Melee.Events;

namespace Content.Shared._Sunrise.ClockworkCult.Arsenal;

public sealed partial class ClockworkArsenalSystem
{
    private void InitializeSpear()
    {
        SubscribeLocalEvent<ClockworkSpearComponent, ThrownEvent>(OnSpearThrown);
        SubscribeLocalEvent<ClockworkSpearComponent, ThrowDoHitEvent>(OnSpearDoHit);
        SubscribeLocalEvent<ClockworkSpearComponent, LandEvent>(OnSpearLand);

        SubscribeLocalEvent<ClockworkSpearComponent, MeleeHitEvent>(OnSpearMeleeHit);
    }

    private void OnSpearThrown(Entity<ClockworkSpearComponent> spear, ref ThrownEvent args)
    {
        if (args.User == null)
            return;

        var user = args.User.Value;

        if (!_cultistQuery.HasComponent(user))
        {
            if (_thrownItemQuery.TryGetComponent(spear.Owner, out var thrownItem))
                _thrown.StopThrow(spear.Owner, thrownItem);

            _transform.SetCoordinates(spear.Owner, _transform.GetMoverCoordinates(user));

            var damage = new DamageSpecifier { DamageDict = { ["Piercing"] = 25 } };
            _damageable.TryChangeDamage(user, damage, origin: spear.Owner);

            _audio.PlayPvs(SparksSound, user);
            _popup.PopupEntity(Loc.GetString("clockwork-spear-rejected"), user, user, PopupType.LargeCaution);
            return;
        }

        spear.Comp.LastThrower = user;
        Dirty(spear);
    }

    private void OnSpearDoHit(Entity<ClockworkSpearComponent> spear, ref ThrowDoHitEvent args)
    {
        var thrower = spear.Comp.LastThrower;

        if (HasComp<ClockworkSpearDisableEnchantComponent>(spear.Owner))
        {
            if (!_cultistQuery.HasComponent(args.Target))
            {
                if (HasComp<BorgChassisComponent>(args.Target))
                {
                    _emp.EmpPulse(_transform.GetMapCoordinates(args.Target), 1.5f, 50f, TimeSpan.FromSeconds(10));
                }
                else
                {
                    _stamina.TakeStaminaDamage(args.Target, 35f, source: thrower, with: spear.Owner);
                }

                _audio.PlayPvs(SparksSound, args.Target);
                _popup.PopupEntity(Loc.GetString("clockwork-spear-disabled"), args.Target, thrower);

                if (_activeEnchantQuery.TryGetComponent(spear.Owner, out var active))
                    _enchant.DeductCharge((spear.Owner, active), user: thrower);
            }
        }

        if (thrower != null)
        {
            TryReturnSpear(spear, thrower.Value);
        }
    }

    private void OnSpearLand(Entity<ClockworkSpearComponent> spear, ref LandEvent args)
    {
        if (spear.Comp.LastThrower is { } thrower)
        {
            TryReturnSpear(spear, thrower);
        }
    }

    public bool CanReturnSpear(Entity<ClockworkSpearComponent> spear, EntityUid thrower, bool quiet = false)
    {
        if (!Exists(spear.Owner) || !Exists(thrower))
            return false;

        if (!_cultistQuery.HasComponent(thrower))
            return false;

        return true;
    }

    public bool TryReturnSpear(Entity<ClockworkSpearComponent> spear, EntityUid thrower)
    {
        if (!CanReturnSpear(spear, thrower))
            return false;

        ReturnSpear(spear, thrower);
        return true;
    }

    private void ReturnSpear(Entity<ClockworkSpearComponent> spear, EntityUid thrower)
    {
        if (_thrownItemQuery.TryGetComponent(spear.Owner, out var thrownItem))
            _thrown.StopThrow(spear.Owner, thrownItem);

        if (!_hands.TryPickupAnyHand(thrower, spear.Owner, animate: false))
        {
            _transform.SetCoordinates(spear.Owner, _transform.GetMoverCoordinates(thrower));
        }

        _audio.PlayPvs(SparksSound, thrower);
        _popup.PopupEntity(Loc.GetString("clockwork-spear-returned"), thrower, thrower);

        spear.Comp.LastThrower = null;
        Dirty(spear);
    }

    private void OnSpearMeleeHit(Entity<ClockworkSpearComponent> spear, ref MeleeHitEvent args)
    {
        if (args.HitEntities.Count == 0)
            return;

        if (!_wieldableQuery.TryGetComponent(spear.Owner, out var wieldable) || !wieldable.Wielded)
            return;

        if (HasComp<ClockworkSpearConfuseEnchantComponent>(spear.Owner))
        {
            var hitAny = false;
            foreach (var target in args.HitEntities)
            {
                if (_cultistQuery.HasComponent(target))
                    continue;

                hitAny = true;
                _statusEffects.TryAddStatusEffect<SeeingRainbowsStatusEffectComponent>(target, "SeeingRainbows", TimeSpan.FromSeconds(25), true);
                _stutter.DoStutter(target, TimeSpan.FromSeconds(25), refresh: true);
                _jitter.DoJitter(target, TimeSpan.FromSeconds(12), refresh: true);
                _popup.PopupEntity(Loc.GetString("clockwork-spear-confused"), target, args.User);
            }

            if (hitAny && _activeEnchantQuery.TryGetComponent(spear.Owner, out var active))
                _enchant.DeductCharge((spear.Owner, active), user: args.User);
        }

        if (HasComp<ClockworkSpearDisableEnchantComponent>(spear.Owner))
        {
            var hitAny = false;
            foreach (var target in args.HitEntities)
            {
                if (_cultistQuery.HasComponent(target))
                    continue;

                hitAny = true;
                if (HasComp<BorgChassisComponent>(target))
                {
                    _emp.EmpPulse(_transform.GetMapCoordinates(target), 1.5f, 50f, TimeSpan.FromSeconds(10));
                }
                else
                {
                    _stamina.TakeStaminaDamage(target, 65f, source: args.User, with: spear.Owner);
                }

                _audio.PlayPvs(SparksSound, target);
                _popup.PopupEntity(Loc.GetString("clockwork-spear-disabled"), target, args.User);
            }

            if (hitAny && _activeEnchantQuery.TryGetComponent(spear.Owner, out var active))
                _enchant.DeductCharge((spear.Owner, active), user: args.User);
        }
    }
}
