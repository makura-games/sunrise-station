using Content.Shared._Sunrise.ClockworkCult.Arsenal.Components;
using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared.Damage;
using Content.Shared.Damage.Systems;
using Content.Shared.Popups;
using Content.Shared.Throwing;
using Content.Shared.Weapons.Melee.Events;

namespace Content.Shared._Sunrise.ClockworkCult.Arsenal;

public sealed partial class ClockworkArsenalSystem
{
    private void InitializeSpear()
    {
        SubscribeLocalEvent<ClockworkThrownWeaponComponent, ThrownEvent>(OnThrownWeaponThrown);
        SubscribeLocalEvent<ClockworkCultistComponent, ThrowHitByEvent>(OnCultistThrowHitBy);
        SubscribeLocalEvent<ClockworkCultistComponent, BeforeDamageChangedEvent>(OnCultistBeforeDamageChanged);
        SubscribeLocalEvent<ClockworkThrownWeaponComponent, ThrowDoHitEvent>(OnThrownWeaponDoHit);

        SubscribeLocalEvent<ClockworkSpearComponent, ThrownEvent>(OnSpearThrown);
        SubscribeLocalEvent<ClockworkSpearComponent, MeleeHitEvent>(OnSpearMeleeHit);
    }

    private void OnThrownWeaponThrown(Entity<ClockworkThrownWeaponComponent> weapon, ref ThrownEvent args)
    {
        if (weapon.Comp.RestorePending)
            RestoreThrownWeaponState(weapon);
    }

    private void OnCultistThrowHitBy(Entity<ClockworkCultistComponent> cultist, ref ThrowHitByEvent args)
    {
        if (!TryComp<ClockworkThrownWeaponComponent>(args.Thrown, out var thrownWeapon))
            return;

        if (cultist.Owner == args.Component.Thrower)
            return;

        var curTick = _timing.CurTick.Value;

        if (_embedQuery.TryGetComponent(args.Thrown, out var embed) && embed.EmbedOnThrow)
        {
            thrownWeapon.RestoreEmbedOnThrow = true;
            embed.EmbedOnThrow = false;
            if (_net.IsServer)
                Dirty(args.Thrown, embed);

            thrownWeapon.RestorePending = true;
            thrownWeapon.RestoreAfterTick = curTick;
        }

        _suppressedThrowDamage[cultist.Owner] = (args.Component.Thrower, curTick);
    }

    private void OnCultistBeforeDamageChanged(Entity<ClockworkCultistComponent> cultist, ref BeforeDamageChangedEvent args)
    {
        if (_suppressedThrowDamage.TryGetValue(cultist.Owner, out var entry)
            && entry.Tick == _timing.CurTick.Value
            && (entry.Thrower == args.Origin || args.Origin == null))
        {
            args.Cancelled = true;
        }
    }

    private void OnThrownWeaponDoHit(Entity<ClockworkThrownWeaponComponent> weapon, ref ThrowDoHitEvent args)
    {
        if (!_cultistQuery.HasComponent(args.Target) || args.Target == args.Component.Thrower)
            return;

        if (_hands.TryPickupAnyHand(args.Target, weapon.Owner, animate: false))
        {
            _thrown.StopThrow(weapon.Owner, args.Component);

            if (_net.IsServer)
            {
                _audio.PlayPvs(CatchSound, args.Target);
                _popup.PopupEntity(Loc.GetString("clockwork-spear-caught", ("item", weapon.Owner)), args.Target, args.Target);
            }

            return;
        }

        if (_net.IsServer)
        {
            _audio.PlayPvs(ClashSound, args.Target);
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

            var damage = new DamageSpecifier { DamageDict = { ["Piercing"] = 25 } };
            _damageable.TryChangeDamage(user, damage, origin: spear.Owner);

            _audio.PlayPvs(SparksSound, user);
            _popup.PopupEntity(Loc.GetString("clockwork-spear-rejected"), user, user, PopupType.LargeCaution);
            return;
        }

        spear.Comp.LastThrower = user;
        Dirty(spear);
    }

    private void OnSpearMeleeHit(Entity<ClockworkSpearComponent> spear, ref MeleeHitEvent args)
    {
        if (!args.IsHit || args.HitEntities.Count == 0)
            return;

        if (!_wieldableQuery.TryGetComponent(spear.Owner, out var wieldable) || !wieldable.Wielded)
            return;

        if (!_net.IsServer)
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
                    _statusEffects.TryAddStatusEffectDuration(target, confuse.RainbowStatusEffect, TimeSpan.FromSeconds(30));
                    _stutter.DoStutter(target, TimeSpan.FromSeconds(25), refresh: true);
                    _jitter.DoJitter(target, TimeSpan.FromSeconds(12), refresh: true);
                    _popup.PopupEntity(Loc.GetString("clockwork-spear-confused"), target, args.User);
                }

                if (_activeEnchantQuery.TryGetComponent(spear.Owner, out var active))
                    _enchant.DeductCharge((spear.Owner, active), user: args.User);

                break;
            }
        }

        if (HasComp<ClockworkSpearDisableEnchantComponent>(spear.Owner))
        {
            foreach (var target in args.HitEntities)
            {
                if (_cultistQuery.HasComponent(target) || !_mobStateQuery.HasComponent(target))
                    continue;

                var targetCoords = _transform.GetMapCoordinates(target);
                if (_borgQuery.HasComponent(target))
                {
                    _emp.EmpPulse(targetCoords, 1.5f, 1500f, TimeSpan.FromSeconds(10), args.User);
                    _expandingWave.SpawnEmpWave(targetCoords, 1.5f);
                }
                else
                {
                    _emp.EmpPulse(targetCoords, 1.2f, 5000f, TimeSpan.FromSeconds(10), args.User);
                    _expandingWave.SpawnEmpWave(targetCoords, 1.2f);
                    _stamina.TakeStaminaDamage(target, 65f, source: args.User, with: spear.Owner);
                }

                _audio.PlayPvs(SparksSound, target);
                _popup.PopupEntity(Loc.GetString("clockwork-spear-disabled"), target, args.User);

                if (_activeEnchantQuery.TryGetComponent(spear.Owner, out var active))
                    _enchant.DeductCharge((spear.Owner, active), user: args.User);

                break;
            }
        }
    }
}
