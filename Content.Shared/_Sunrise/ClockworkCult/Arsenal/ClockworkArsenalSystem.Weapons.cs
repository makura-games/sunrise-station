using System.Numerics;
using Content.Shared._Sunrise.ClockworkCult.Arsenal.Components;
using Content.Shared.Damage;
using Content.Shared.FixedPoint;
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
    private static readonly TimeSpan ImpactTrackerLifetime = TimeSpan.FromSeconds(2.5);

    private void InitializeWeapons()
    {
        SubscribeLocalEvent<ClockworkHammerCrushEnchantComponent, MeleeHitEvent>(OnHammerCrushHit);
        SubscribeLocalEvent<ClockworkHammerKnockoffEnchantComponent, MeleeHitEvent>(OnHammerKnockoffHit);

        SubscribeLocalEvent<ClockworkSwordComponent, UseInHandEvent>(OnSwordMenuUseInHand);
        SubscribeLocalEvent<ClockworkSwordBloodshedEnchantComponent, MeleeHitEvent>(OnSwordBloodshedHit);
        SubscribeLocalEvent<ClockworkSwordsmanBuffComponent, GetMeleeDamageEvent>(OnSwordGetMeleeDamage);
        SubscribeLocalEvent<ClockworkSwordsmanBuffComponent, ComponentShutdown>(OnSwordsmanBuffShutdown);
        SubscribeLocalEvent<ClockworkSwordsmanBuffComponent, GotUnequippedHandEvent>(OnSwordsmanHandUnequipped);
        SubscribeLocalEvent<ClockworkSwordsmanBuffComponent, DroppedEvent>(OnSwordsmanDropped);

        SubscribeLocalEvent<ClockworkBucklerComponent, UseInHandEvent>(OnBucklerMenuUseInHand);
        SubscribeLocalEvent<ClockworkBucklerPushoffEnchantComponent, MeleeHitEvent>(OnBucklerPushoffHit);

        SubscribeLocalEvent<ClockworkKnockbackImpactComponent, StartCollideEvent>(OnKnockbackStartCollide);
        SubscribeLocalEvent<ClockworkKnockbackImpactComponent, StopThrowEvent>(OnKnockbackStopThrow);
        SubscribeLocalEvent<ClockworkKnockbackImpactComponent, LandEvent>(OnKnockbackLand);
    }

    #region Часовой Молот и Отбрасывание

    private void OnHammerCrushHit(Entity<ClockworkHammerCrushEnchantComponent> ent, ref MeleeHitEvent args)
    {
        if (!args.IsHit || args.HitEntities.Count == 0)
            return;

        if (!_wieldableQuery.TryGetComponent(ent.Owner, out var wieldable) || !wieldable.Wielded)
            return;

        if (!_net.IsServer)
            return;

        foreach (var target in args.HitEntities)
        {
            if (_cultistQuery.HasComponent(target) || !_mobStateQuery.HasComponent(target))
                continue;

            if (_bibleUserQuery.HasComponent(target))
            {
                _popup.PopupEntity(Loc.GetString("clockwork-holy-resisted"), target, args.User);
            }
            else
            {
                _stun.TryKnockdown(target, ent.Comp.KnockdownDuration, refresh: true, force: true);

                var bonusDmg = ent.Comp.BonusDamage;
                _damageable.TryChangeDamage(target, bonusDmg, origin: args.User);
                _emp.EmpPulse(_transform.GetMapCoordinates(target), ent.Comp.EmpRange, ent.Comp.EmpEnergy, ent.Comp.EmpDuration, args.User);

                _audio.PlayPvs(ent.Comp.SparksSound, target);
                _popup.PopupEntity(Loc.GetString("clockwork-hammer-crushed"), target, args.User);
            }

            if (_activeEnchantQuery.TryGetComponent(ent.Owner, out var active))
                _enchant.DeductCharge((ent.Owner, active), user: args.User);

            break;
        }
    }

    private void OnHammerKnockoffHit(Entity<ClockworkHammerKnockoffEnchantComponent> ent, ref MeleeHitEvent args)
    {
        if (!args.IsHit || args.HitEntities.Count == 0)
            return;

        if (!_wieldableQuery.TryGetComponent(ent.Owner, out var wieldable) || !wieldable.Wielded)
            return;

        if (!_net.IsServer)
            return;

        var userPos = _transform.GetWorldPosition(args.User);

        foreach (var target in args.HitEntities)
        {
            if (_cultistQuery.HasComponent(target) || !_mobStateQuery.HasComponent(target))
                continue;

            var targetPos = _transform.GetWorldPosition(target);
            var dir = targetPos - userPos;
            if (dir.LengthSquared() < 0.001f)
                dir = new Vector2(0, 1);

            ApplyKnockbackThrow(target, dir.Normalized() * ent.Comp.ThrowDistance, ent.Comp.ThrowSpeed, args.User, ent.Comp.ImpactDamage, ent.Comp.ImpactKnockdownDuration);
            _audio.PlayPvs(ent.Comp.SparksSound, target);
            _popup.PopupEntity(Loc.GetString("clockwork-hammer-knocked-off"), target, args.User);

            if (_activeEnchantQuery.TryGetComponent(ent.Owner, out var active))
                _enchant.DeductCharge((ent.Owner, active), user: args.User);

            break;
        }
    }

    private void ApplyKnockbackThrow(
        EntityUid target,
        Vector2 direction,
        float speed,
        EntityUid origin,
        float bluntDamage,
        TimeSpan knockdown)
    {
        var impact = EnsureComp<ClockworkKnockbackImpactComponent>(target);
        impact.Origin = origin;
        impact.BluntDamage = bluntDamage;
        impact.KnockdownDuration = knockdown;
        impact.ExpireTime = _timing.CurTime + ImpactTrackerLifetime;
        Dirty(target, impact);

        if (!_throwing.TryThrow(target, direction, speed, origin))
            RemComp<ClockworkKnockbackImpactComponent>(target);
    }

    private void OnKnockbackStartCollide(Entity<ClockworkKnockbackImpactComponent> ent, ref StartCollideEvent args)
    {
        if (ent.Comp.LifeStage >= ComponentLifeStage.Stopping)
            return;

        if (!_net.IsServer)
            return;

        if (args.OtherEntity == ent.Comp.Origin || !args.OtherFixture.Hard)
            return;

        if (!_physicsQuery.TryGetComponent(args.OtherEntity, out var otherPhysics) ||
            otherPhysics.BodyType != BodyType.Static)
            return;

        var dmg = new DamageSpecifier { DamageDict = { ["Blunt"] = ent.Comp.BluntDamage } };
        _damageable.TryChangeDamage(ent.Owner, dmg, origin: ent.Comp.Origin);
        _stun.TryKnockdown(ent.Owner, ent.Comp.KnockdownDuration, refresh: true, force: true);
        _audio.PlayPvs(ent.Comp.SmashSound, ent.Owner);

        if (_thrownItemQuery.TryGetComponent(ent.Owner, out var thrownItem))
            _thrown.StopThrow(ent.Owner, thrownItem);

        RemComp<ClockworkKnockbackImpactComponent>(ent.Owner);
    }

    private void OnKnockbackStopThrow(Entity<ClockworkKnockbackImpactComponent> ent, ref StopThrowEvent args)
    {
        RemComp<ClockworkKnockbackImpactComponent>(ent.Owner);
    }

    private void OnKnockbackLand(Entity<ClockworkKnockbackImpactComponent> ent, ref LandEvent args)
    {
        RemComp<ClockworkKnockbackImpactComponent>(ent.Owner);
    }

    #endregion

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

        // Активируемая чара (Swordsman / Flash) или идущий транс блокируют открытие меню на Z.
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

    private void OnSwordBloodshedHit(Entity<ClockworkSwordBloodshedEnchantComponent> ent, ref MeleeHitEvent args)
    {
        if (!args.IsHit || args.HitEntities.Count == 0)
            return;

        if (!_net.IsServer)
            return;

        foreach (var target in args.HitEntities)
        {
            if (_cultistQuery.HasComponent(target)
                || !_mobStateQuery.HasComponent(target)
                || !_bloodstreamQuery.HasComponent(target))
                continue;

            _bloodstream.TryModifyBleedAmount(target, ent.Comp.BleedAmount);
            _bloodstream.TryBleedOut(target, FixedPoint2.New(100));
            _chat.TryEmoteWithChat(target, "Scream");
            _audio.PlayPvs(ent.Comp.PierceSound, target);
            _popup.PopupEntity(Loc.GetString("clockwork-sword-bloodshed"), target, args.User);

            if (_activeEnchantQuery.TryGetComponent(ent.Owner, out var active))
                _enchant.DeductCharge((ent.Owner, active), user: args.User);

            break;
        }
    }

    private void OnSwordGetMeleeDamage(Entity<ClockworkSwordsmanBuffComponent> ent, ref GetMeleeDamageEvent args)
    {
        // По DM во время Swordsman урон снижается до 15 Slash при двукратном ускорении ударов.
        args.Damage = new DamageSpecifier { DamageDict = { ["Slash"] = ent.Comp.BuffedDamage } };
    }

    private void OnSwordsmanBuffShutdown(Entity<ClockworkSwordsmanBuffComponent> ent, ref ComponentShutdown args)
    {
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

    public bool CanActivateSwordsman(Entity<ClockworkSwordSwordsmanEnchantComponent> sword, EntityUid user, bool quiet = false)
    {
        if (!_cultistQuery.HasComponent(user))
            return false;

        if (!_hands.IsHolding(user, sword.Owner, out _))
        {
            if (!quiet)
                _popup.PopupClient(Loc.GetString("clockwork-item-must-hold", ("item", sword.Owner)), user, user);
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
        buff.BuffedDamage = sword.Comp.Damage;
        buff.Holder = user;
        Dirty(sword.Owner, buff);

        _audio.PlayPredicted(sword.Comp.SparksSound, sword.Owner, user);
        _popup.PopupClient(Loc.GetString("clockwork-sword-swordsman-active"), user, user);
    }

    #endregion

    #region Латунный Баклер

    private void OnBucklerPushoffHit(Entity<ClockworkBucklerPushoffEnchantComponent> buckler, ref MeleeHitEvent args)
    {
        if (!args.IsHit || args.HitEntities.Count == 0)
            return;

        if (!_net.IsServer)
            return;

        var userPos = _transform.GetWorldPosition(args.User);

        foreach (var target in args.HitEntities)
        {
            if (_cultistQuery.HasComponent(target) || !_mobStateQuery.HasComponent(target))
                continue;

            _stun.TryKnockdown(target, buckler.Comp.KnockdownDuration, refresh: true, force: true);
            if (!_borgQuery.HasComponent(target))
                _statusEffects.TryAddStatusEffectDuration(target, buckler.Comp.RainbowStatusEffect, buckler.Comp.RainbowDuration);

            var targetPos = _transform.GetWorldPosition(target);
            var dir = targetPos - userPos;
            if (dir.LengthSquared() < 0.001f)
                dir = new Vector2(0, 1);

            ApplyKnockbackThrow(target, dir.Normalized() * buckler.Comp.ThrowDistance, buckler.Comp.ThrowSpeed, args.User, buckler.Comp.ImpactDamage, buckler.Comp.ImpactKnockdownDuration);
            _audio.PlayPvs(buckler.Comp.SparksSound, target);
            _popup.PopupEntity(Loc.GetString("clockwork-buckler-pushoff"), target, args.User);

            if (_activeEnchantQuery.TryGetComponent(buckler.Owner, out var active))
                _enchant.DeductCharge((buckler.Owner, active), user: args.User);

            break;
        }
    }

    public bool CanActivateBucklerFlash(Entity<ClockworkBucklerFlashEnchantComponent> buckler, EntityUid user, bool quiet = false)
    {
        if (!_cultistQuery.HasComponent(user))
            return false;

        if (!_hands.IsHolding(user, buckler.Owner, out _))
        {
            if (!quiet)
                _popup.PopupClient(Loc.GetString("clockwork-item-must-hold", ("item", buckler.Owner)), user, user);
            return false;
        }

        return true;
    }

    public bool TryActivateBucklerFlash(Entity<ClockworkBucklerFlashEnchantComponent> buckler, EntityUid user)
    {
        if (!CanActivateBucklerFlash(buckler, user))
            return false;

        ActivateBucklerFlash(buckler, user);
        return true;
    }

    private void ActivateBucklerFlash(Entity<ClockworkBucklerFlashEnchantComponent> buckler, EntityUid user)
    {
        _audio.PlayPredicted(buckler.Comp.FlashSound, buckler.Owner, user);
        _popup.PopupClient(Loc.GetString("clockwork-buckler-flashed"), user, user);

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
                _statusEffects.TryAddStatusEffectDuration(target, buckler.Comp.RainbowStatusEffect, buckler.Comp.RainbowDuration);
            }

            if (_activeEnchantQuery.TryGetComponent(buckler.Owner, out var active))
                _enchant.DeductCharge((buckler.Owner, active), user: user);
        }
    }

    #endregion
}
