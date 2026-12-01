using Content.Shared._Sunrise.ClockworkCult.Arsenal.Components;
using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared.Damage;
using Content.Shared._Sunrise.Throwing;
using Content.Shared._Sunrise.Throwing.Components;
using Content.Shared.Popups;
using Content.Shared.Throwing;
using Content.Shared.Humanoid;
using Content.Shared.Random.Helpers;
using Content.Shared.Weapons.Melee.Events;

namespace Content.Shared._Sunrise.ClockworkCult.Arsenal;

public sealed partial class ClockworkArsenalSystem
{
    private void InitializeSpear()
    {
        SubscribeLocalEvent<ClockworkThrownWeaponComponent, ThrownDamageAttemptEvent>(OnThrownDamageAttempt);
        SubscribeLocalEvent<ClockworkThrownWeaponComponent, ThrowDoHitEvent>(OnThrownWeaponDoHit,
            before: [typeof(Content.Shared.Projectiles.SharedProjectileSystem)]);

        SubscribeLocalEvent<ClockworkSpearComponent, ThrownEvent>(OnSpearThrown);
        SubscribeLocalEvent<ClockworkSpearMeleeEnchantComponent, MeleeHitEvent>(OnSpearMeleeHit);
    }

    private void OnThrownDamageAttempt(Entity<ClockworkThrownWeaponComponent> weapon, ref ThrownDamageAttemptEvent args)
    {
        if (_net.IsServer && args.Target != args.Thrower && _cultistQuery.HasComponent(args.Target))
            args.Cancelled = true;
    }

    private void OnThrownWeaponDoHit(Entity<ClockworkThrownWeaponComponent> weapon, ref ThrowDoHitEvent args)
    {
        if (_embedQuery.HasComp(weapon.Owner) &&
            (!HasComp<HumanoidProfileComponent>(args.Target) ||
             _cultistQuery.HasComp(args.Target) ||
             (TryComp<ClockworkSpearComponent>(weapon.Owner, out var spear) &&
              !SharedRandomExtensions.PredictedProb(_timing, Math.Clamp(spear.EmbedChance, 0f, 1f),
                  GetNetEntity(weapon.Owner), GetNetEntity(args.Target)))))
            args = args with { PreventEmbedding = true };

        if (TryComp<SunriseThrownItemDamageComponent>(weapon.Owner, out var thrownDamage) &&
            thrownDamage.UsePhysicsBounce && _thrownItemQuery.HasComp(weapon.Owner))
            _thrown.StopThrow(weapon.Owner, args.Component);

        if (!_cultistQuery.HasComponent(args.Target) || args.Target == args.Component.Thrower)
            return;

        if (_hands.TryPickupAnyHand(args.Target, weapon.Owner, animate: false))
        {
            if (_thrownItemQuery.HasComp(weapon.Owner))
                _thrown.StopThrow(weapon.Owner, args.Component);

            if (_net.IsServer)
            {
                _audio.PlayPvs(weapon.Comp.CatchSound, args.Target);
                _popup.PopupEntity(Loc.GetString("clockwork-spear-caught", ("item", weapon.Owner)), args.Target, args.Target);
            }

            return;
        }

        if (_net.IsServer)
        {
            _audio.PlayPvs(weapon.Comp.ClashSound, args.Target);
            _popup.PopupEntity(Loc.GetString("clockwork-thrown-bounced", ("item", weapon.Owner)), args.Target, args.Target);
        }
    }

    private void OnSpearThrown(Entity<ClockworkSpearComponent> spear, ref ThrownEvent args)
    {
        if (args.User is not { } user)
            return;

        if (!_cultistQuery.HasComponent(user))
        {
            if (!_net.IsServer)
                return;

            if (_thrownItemQuery.TryGetComponent(spear.Owner, out var thrownItem))
                _thrown.StopThrow(spear.Owner, thrownItem);

            _transform.SetCoordinates(spear.Owner, _transform.GetMoverCoordinates(user));

            var damage = spear.Comp.NonCultistDamage;
            _damageable.TryChangeDamage(user, damage, origin: spear.Owner);

            _audio.PlayPvs(spear.Comp.SparksSound, user);
            _popup.PopupEntity(Loc.GetString("clockwork-spear-rejected"), user, user, PopupType.LargeCaution);
            return;
        }

    }

    private void OnSpearMeleeHit(Entity<ClockworkSpearMeleeEnchantComponent> spear, ref MeleeHitEvent args)
    {
        if (!_net.IsServer || !args.IsHit || args.HitEntities.Count == 0)
            return;

        if (spear.Comp.RequiresWielding && (!_wieldableQuery.TryGetComponent(spear.Owner, out var wieldable) || !wieldable.Wielded))
            return;

        if (TryComp<ClockworkSpearConfuseEnchantComponent>(spear.Owner, out var confuse))
        {
            foreach (var target in args.HitEntities)
            {
                if (_cultistQuery.HasComponent(target)
                    || !_mobStateQuery.HasComponent(target)
                    || _borgQuery.HasComponent(target))
                    continue;

                if (_bibleUserQuery.HasComponent(target))
                {
                    _popup.PopupEntity(Loc.GetString("clockwork-holy-resisted"), target, args.User);
                }
                else
                {
                    _statusEffects.TryAddStatusEffectDuration(target, confuse.RainbowStatusEffect, confuse.RainbowDuration);
                    _stutter.DoStutter(target, confuse.StutterDuration, refresh: true);
                    _jitter.DoJitter(target, confuse.JitterDuration, refresh: true);
                    _popup.PopupEntity(Loc.GetString("clockwork-spear-confused"), target, args.User);
                }

                if (_activeEnchantQuery.TryGetComponent(spear.Owner, out var active))
                    _enchant.DeductCharge((spear.Owner, active), user: args.User);

                break;
            }
        }

        if (TryComp<ClockworkSpearDisableEnchantComponent>(spear.Owner, out var disable))
        {
            foreach (var target in args.HitEntities)
            {
                if (_cultistQuery.HasComponent(target) || !_mobStateQuery.HasComponent(target))
                    continue;

                var targetCoords = _transform.GetMapCoordinates(target);
                if (_borgQuery.HasComponent(target))
                {
                    _emp.EmpPulse(targetCoords, disable.BorgEmpRange, disable.BorgEmpEnergy, disable.EmpDuration, args.User);
                    _expandingWave.SpawnEmpWave(targetCoords, disable.BorgEmpRange);
                }
                else
                {
                    _emp.EmpPulse(targetCoords, disable.HumanoidEmpRange, disable.HumanoidEmpEnergy, disable.EmpDuration, args.User);
                    _expandingWave.SpawnEmpWave(targetCoords, disable.HumanoidEmpRange);
                    _stamina.TakeStaminaDamage(target, disable.StaminaDamage, source: args.User, with: spear.Owner);
                }

                _audio.PlayPvs(disable.SparksSound, target);
                _popup.PopupEntity(Loc.GetString("clockwork-spear-disabled"), target, args.User);

                if (_activeEnchantQuery.TryGetComponent(spear.Owner, out var active))
                    _enchant.DeductCharge((spear.Owner, active), user: args.User);

                break;
            }
        }
    }
}
