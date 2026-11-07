using System.Numerics;
using Content.Shared._Sunrise.ClockworkCult.Arsenal.Components;
using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared.Damage;
using Content.Shared.Interaction;
using Content.Shared.Interaction.Components;
using Content.Shared.Interaction.Events;
using Content.Shared.Popups;
using Content.Shared.Weapons.Melee;
using Content.Shared.Weapons.Melee.Events;

namespace Content.Shared._Sunrise.ClockworkCult.Arsenal;

public sealed partial class ClockworkArsenalSystem
{
    private void InitializeWeapons()
    {
        SubscribeLocalEvent<ClockworkHammerCrushEnchantComponent, MeleeHitEvent>(OnHammerCrushHit);
        SubscribeLocalEvent<ClockworkHammerKnockoffEnchantComponent, MeleeHitEvent>(OnHammerKnockoffHit);

        SubscribeLocalEvent<ClockworkSwordBloodshedEnchantComponent, MeleeHitEvent>(OnSwordBloodshedHit);
        SubscribeLocalEvent<ClockworkSwordSwordsmanEnchantComponent, UseInHandEvent>(OnSwordUseInHand);

        SubscribeLocalEvent<ClockworkBucklerPushoffEnchantComponent, MeleeHitEvent>(OnBucklerPushoffHit);
        SubscribeLocalEvent<ClockworkBucklerFlashEnchantComponent, UseInHandEvent>(OnBucklerFlashUseInHand);
    }

    #region Часовой Молот

    private void OnHammerCrushHit(Entity<ClockworkHammerCrushEnchantComponent> ent, ref MeleeHitEvent args)
    {
        if (args.HitEntities.Count == 0)
            return;

        if (!_wieldableQuery.TryGetComponent(ent.Owner, out var wieldable) || !wieldable.Wielded)
            return;

        var hitAny = false;
        foreach (var target in args.HitEntities)
        {
            if (_cultistQuery.HasComponent(target))
                continue;

            hitAny = true;
            _stun.TryKnockdown(target, TimeSpan.FromSeconds(3), refresh: true);

            var bonusDmg = new DamageSpecifier { DamageDict = { ["Blunt"] = 15 } };
            _damageable.TryChangeDamage(target, bonusDmg, origin: args.User);

            _audio.PlayPvs(SparksSound, target);
            _popup.PopupEntity(Loc.GetString("clockwork-hammer-crushed"), target, args.User);
        }

        if (hitAny && _activeEnchantQuery.TryGetComponent(ent.Owner, out var active))
            _enchant.DeductCharge((ent.Owner, active), user: args.User);
    }

    private void OnHammerKnockoffHit(Entity<ClockworkHammerKnockoffEnchantComponent> ent, ref MeleeHitEvent args)
    {
        if (args.HitEntities.Count == 0)
            return;

        if (!_wieldableQuery.TryGetComponent(ent.Owner, out var wieldable) || !wieldable.Wielded)
            return;

        var userPos = _transform.GetWorldPosition(args.User);
        var hitAny = false;

        foreach (var target in args.HitEntities)
        {
            if (_cultistQuery.HasComponent(target))
                continue;

            hitAny = true;
            var targetPos = _transform.GetWorldPosition(target);
            var dir = targetPos - userPos;

            if (dir.LengthSquared() < 0.001f)
                dir = new Vector2(0, 1);

            _throwing.TryThrow(target, dir.Normalized() * 5f, 15f, args.User);
            _audio.PlayPvs(SparksSound, target);
            _popup.PopupEntity(Loc.GetString("clockwork-hammer-knocked-off"), target, args.User);
        }

        if (hitAny && _activeEnchantQuery.TryGetComponent(ent.Owner, out var active))
            _enchant.DeductCharge((ent.Owner, active), user: args.User);
    }

    #endregion

    #region Часовой Меч

    private void OnSwordBloodshedHit(Entity<ClockworkSwordBloodshedEnchantComponent> ent, ref MeleeHitEvent args)
    {
        if (args.HitEntities.Count == 0)
            return;

        var hitAny = false;
        foreach (var target in args.HitEntities)
        {
            if (_cultistQuery.HasComponent(target))
                continue;

            hitAny = true;
            _bloodstream.TryModifyBleedAmount(target, 12f);
            _popup.PopupEntity(Loc.GetString("clockwork-sword-bloodshed"), target, args.User);
        }

        if (hitAny && _activeEnchantQuery.TryGetComponent(ent.Owner, out var active))
            _enchant.DeductCharge((ent.Owner, active), user: args.User);
    }

    private void OnSwordUseInHand(Entity<ClockworkSwordSwordsmanEnchantComponent> sword, ref UseInHandEvent args)
    {
        if (args.Handled)
            return;

        if (TryActivateSwordsman(sword, args.User))
            args.Handled = true;
    }

    public bool CanActivateSwordsman(Entity<ClockworkSwordSwordsmanEnchantComponent> sword, EntityUid user, bool quiet = false)
    {
        if (!_cultistQuery.HasComponent(user))
            return false;

        if (HasComp<ClockworkSwordsmanBuffComponent>(sword.Owner))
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
        EnsureComp<UnremoveableComponent>(sword.Owner);

        var originalRate = 1.25f;
        if (_meleeQuery.TryGetComponent(sword.Owner, out var melee))
        {
            originalRate = melee.AttackRate;
            melee.AttackRate = 2.5f;
            Dirty(sword.Owner, melee);
        }

        var buff = EnsureComp<ClockworkSwordsmanBuffComponent>(sword.Owner);
        buff.EndTime = _timing.CurTime + TimeSpan.FromSeconds(9);
        buff.OriginalAttackRate = originalRate;
        Dirty(sword.Owner, buff);

        _audio.PlayPredicted(SparksSound, sword.Owner, user);
        _popup.PopupEntity(Loc.GetString("clockwork-sword-swordsman-active"), user, user);
    }

    #endregion

    #region Латунный Баклер

    private void OnBucklerPushoffHit(Entity<ClockworkBucklerPushoffEnchantComponent> buckler, ref MeleeHitEvent args)
    {
        if (args.HitEntities.Count == 0)
            return;

        var userPos = _transform.GetWorldPosition(args.User);
        var hitAny = false;

        foreach (var target in args.HitEntities)
        {
            if (_cultistQuery.HasComponent(target))
                continue;

            hitAny = true;
            _stun.TryKnockdown(target, TimeSpan.FromSeconds(4), refresh: true);

            var targetPos = _transform.GetWorldPosition(target);
            var dir = targetPos - userPos;

            if (dir.LengthSquared() < 0.001f)
                dir = new Vector2(0, 1);

            _throwing.TryThrow(target, dir.Normalized() * 3f, 10f, args.User);
            _audio.PlayPvs(SparksSound, target);
            _popup.PopupEntity(Loc.GetString("clockwork-buckler-pushoff"), target, args.User);
        }

        if (hitAny && _activeEnchantQuery.TryGetComponent(buckler.Owner, out var active))
            _enchant.DeductCharge((buckler.Owner, active), user: args.User);
    }

    private void OnBucklerFlashUseInHand(Entity<ClockworkBucklerFlashEnchantComponent> buckler, ref UseInHandEvent args)
    {
        if (args.Handled)
            return;

        if (TryActivateBucklerFlash(buckler, args.User))
            args.Handled = true;
    }

    public bool CanActivateBucklerFlash(Entity<ClockworkBucklerFlashEnchantComponent> buckler, EntityUid user, bool quiet = false)
    {
        if (!_cultistQuery.HasComponent(user))
            return false;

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
        _audio.PlayPredicted(FlashSound, buckler.Owner, user);

        var userCoords = _transform.GetMapCoordinates(user);
        foreach (var ent in _lookup.GetEntitiesInRange(userCoords, 3f))
        {
            if (_cultistQuery.HasComponent(ent))
                continue;

            _flash.Flash(ent, user, buckler.Owner, TimeSpan.FromSeconds(4), 0.8f);
        }

        _popup.PopupEntity(Loc.GetString("clockwork-buckler-flashed"), user, user);

        if (_activeEnchantQuery.TryGetComponent(buckler.Owner, out var active))
            _enchant.DeductCharge((buckler.Owner, active), user: user);
    }

    #endregion
}
