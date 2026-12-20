using System.Numerics;
using Content.Shared._Sunrise.ClockworkCult.Arsenal.Components;
using Content.Shared.Damage;
using Content.Shared.FixedPoint;
using Content.Shared.Flash;
using Content.Shared.Hands;
using Content.Shared.Interaction.Components;
using Content.Shared.Interaction.Events;
using Content.Shared.Popups;
using Content.Shared.Throwing;
using Content.Shared.Weapons.Melee.Events;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Events;

namespace Content.Shared._Sunrise.ClockworkCult.Arsenal;

public sealed partial class ClockworkArsenalSystem
{
    private void InitializeWeapons()
    {
        SubscribeLocalEvent<ClockworkSwordComponent, UseInHandEvent>(OnSwordMenuUseInHand);
        SubscribeLocalEvent<ClockworkBloodshedComponent, MeleeHitEvent>(OnBloodshed);
        SubscribeLocalEvent<ClockworkSwordsmanBuffComponent, GetMeleeDamageEvent>(OnSwordGetMeleeDamage);
        SubscribeLocalEvent<ClockworkSwordsmanBuffComponent, ComponentShutdown>(OnSwordsmanBuffShutdown);
        SubscribeLocalEvent<ClockworkSwordsmanBuffComponent, GotUnequippedHandEvent>(OnSwordsmanHandUnequipped);
        SubscribeLocalEvent<ClockworkSwordsmanBuffComponent, DroppedEvent>(OnSwordsmanDropped);

        SubscribeLocalEvent<ClockworkBucklerComponent, UseInHandEvent>(OnBucklerMenuUseInHand);
        SubscribeLocalEvent<ClockworkBucklerFlashEnchantComponent, AfterFlashedEvent>(OnBucklerFlashed);
    }

    private void OnBucklerFlashed(Entity<ClockworkBucklerFlashEnchantComponent> buckler, ref AfterFlashedEvent args)
    {
        if (_net.IsServer && args.Used == buckler.Owner && !_cultistQuery.HasComp(args.Target))
            _statusEffects.TryAddStatusEffectDuration(args.Target,
                buckler.Comp.ConfusionStatusEffect, buckler.Comp.ConfusionDuration);
    }

    #region Общее радиальное меню чар и Часовой Меч

    private void OnSwordMenuUseInHand(Entity<ClockworkSwordComponent> sword, ref UseInHandEvent args)
    {
        if (args.Handled)
            return;

        if (TryOpenWeaponEnchantMenu(sword.Owner, args.User))
            args.Handled = true;
    }

    private void OnBucklerMenuUseInHand(Entity<ClockworkBucklerComponent> buckler, ref UseInHandEvent args)
    {
        if (args.Handled)
            return;

        if (TryOpenWeaponEnchantMenu(buckler.Owner, args.User))
            args.Handled = true;
    }

    public bool CanOpenWeaponEnchantMenu(EntityUid weapon, EntityUid user, bool quiet = false)
    {
        if (!_cultistQuery.HasComponent(user))
            return false;

        if (HasComp<ClockworkEnchantActivatableComponent>(weapon) || _swordsmanBuffQuery.HasComponent(weapon))
            return false;

        return _enchantableQuery.HasComponent(weapon);
    }

    public bool TryOpenWeaponEnchantMenu(EntityUid weapon, EntityUid user)
    {
        if (!CanOpenWeaponEnchantMenu(weapon, user))
            return false;

        if (!_enchantableQuery.TryGetComponent(weapon, out var enchantable))
            return false;

        _enchant.OpenEnchantSelectionMenu(weapon, (weapon, enchantable), user);
        return true;
    }

    private void OnSwordGetMeleeDamage(Entity<ClockworkSwordsmanBuffComponent> ent, ref GetMeleeDamageEvent args)
    {
        args.Damage = new DamageSpecifier(ent.Comp.BuffedDamage);
    }

    private void OnSwordsmanBuffShutdown(Entity<ClockworkSwordsmanBuffComponent> ent, ref ComponentShutdown args)
    {
        if (_timing.ApplyingState)
            return;

        if (ent.Comp.AddedUnremoveable)
            RemComp<UnremoveableComponent>(ent.Owner);

        if (_meleeQuery.TryGetComponent(ent.Owner, out var melee))
        {
            melee.AttackRate = ent.Comp.OriginalAttackRate;
            Dirty(ent.Owner, melee);
        }
    }

    private void OnSwordsmanHandUnequipped(Entity<ClockworkSwordsmanBuffComponent> ent, ref GotUnequippedHandEvent args)
    {
        EndSwordsmanBuff(ent, deductCharge: true, notify: false);
    }

    private void OnSwordsmanDropped(Entity<ClockworkSwordsmanBuffComponent> ent, ref DroppedEvent args)
    {
        EndSwordsmanBuff(ent, deductCharge: true, notify: false);
    }

    public bool CanActivateSwordsman(Entity<ClockworkSwordSwordsmanEnchantComponent> sword,
        EntityUid user,
        bool quiet = false)
    {
        if (!_cultistQuery.HasComponent(user))
            return false;

        if (!_hands.IsHolding(user, sword.Owner, out _))
        {
            if (!quiet)
                _popup.PopupEntity(Loc.GetString("clockwork-item-must-hold", ("item", sword.Owner)), user, user);
            return false;
        }

        if (!_meleeQuery.HasComponent(sword.Owner) || _swordsmanBuffQuery.HasComponent(sword.Owner))
            return false;

        return true;
    }

    public bool TryActivateSwordsman(Entity<ClockworkSwordSwordsmanEnchantComponent> sword, EntityUid user)
    {
        if (!CanActivateSwordsman(sword, user))
            return false;

        ActivateSwordsman(sword, user);
        return true;
    }

    private void ActivateSwordsman(Entity<ClockworkSwordSwordsmanEnchantComponent> sword, EntityUid user)
    {
        var addedUnremoveable = !HasComp<UnremoveableComponent>(sword.Owner);
        EnsureComp<UnremoveableComponent>(sword.Owner);

        var melee = _meleeQuery.GetComponent(sword.Owner);
        var originalRate = melee.AttackRate;
        melee.AttackRate = originalRate * sword.Comp.AttackRateMultiplier;
        Dirty(sword.Owner, melee);

        var buff = EnsureComp<ClockworkSwordsmanBuffComponent>(sword.Owner);
        buff.AddedUnremoveable = addedUnremoveable;
        buff.EndTime = _timing.CurTime + sword.Comp.Duration;
        buff.OriginalAttackRate = originalRate;
        buff.BuffedDamage = new DamageSpecifier(sword.Comp.Damage);
        buff.Holder = user;
        Dirty(sword.Owner, buff);

        _audio.PlayPredicted(sword.Comp.SparksSound, sword.Owner, user);
        _popup.PopupEntity(Loc.GetString("clockwork-sword-swordsman-active"), user, user);
    }

    #endregion

    #region Латунный Баклер

    public bool CanActivateBucklerFlash(Entity<ClockworkBucklerFlashEnchantComponent> buckler,
        EntityUid user,
        bool quiet = false)
    {
        if (!_cultistQuery.HasComponent(user))
            return false;

        if (!_hands.IsHolding(user, buckler.Owner, out _))
        {
            if (!quiet)
                _popup.PopupEntity(Loc.GetString("clockwork-item-must-hold", ("item", buckler.Owner)), user, user);
            return false;
        }

        return true;
    }

    private void ActivateBucklerFlash(Entity<ClockworkBucklerFlashEnchantComponent> buckler, EntityUid user)
    {
        _audio.PlayPredicted(buckler.Comp.FlashSound, buckler.Owner, user);
        _popup.PopupEntity(Loc.GetString("clockwork-buckler-flashed"), user, user);

        if (_net.IsServer)
        {
            _pointLight.SetEnabled(buckler.Owner, true);
            _pointLight.SetColor(buckler.Owner, Color.White);
            _pointLight.SetRadius(buckler.Owner, buckler.Comp.LightRadius);
            _pointLight.SetEnergy(buckler.Owner, buckler.Comp.LightEnergy);

            if (TryComp<ClockworkBucklerComponent>(buckler.Owner, out var bucklerComp))
            {
                bucklerComp.LightFlashActive = true;
                bucklerComp.LightOffTime = _timing.CurTime + buckler.Comp.LightDuration;
                Dirty(buckler.Owner, bucklerComp);
            }

            var userCoords = _transform.GetMapCoordinates(user);
            foreach (var target in _lookup.GetEntitiesInRange(userCoords, buckler.Comp.TargetRange))
            {
                if (target == user
                    || _cultistQuery.HasComponent(target)
                    || !_mobStateQuery.HasComponent(target)
                    || _borgQuery.HasComponent(target))
                    continue;

                if (!_examine.InRangeUnOccluded(user, target, buckler.Comp.VisibilityRange))
                    continue;

                _flash.Flash(target, user, buckler.Owner, buckler.Comp.FlashDuration, buckler.Comp.FlashStrength);
            }

            if (_activeEnchantQuery.TryGetComponent(buckler.Owner, out var active))
                _enchant.DeductCharge((buckler.Owner, active), user: user);
        }
    }

    #endregion
}
