using Content.Shared._Sunrise.ClockworkCult.Arsenal.Components;
using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared._Sunrise.Events;
using Content.Shared._Sunrise.FactionEquipment;
using Content.Shared.Actions;
using Content.Shared.Damage;
using Content.Shared.Damage.Systems;
using Content.Shared.Interaction;
using Content.Shared.Interaction.Components;
using Content.Shared.Interaction.Events;
using Content.Shared.Inventory;
using Content.Shared.Movement.Systems;
using Content.Shared.Popups;
using Content.Shared.Stealth.Components;
using Content.Shared.Weapons.Melee;
using Content.Shared.Weapons.Melee.Events;
using Robust.Shared.Maths;

namespace Content.Shared._Sunrise.ClockworkCult.Arsenal;

public sealed partial class ClockworkArsenalSystem
{
    private void InitializeArmor()
    {
        SubscribeLocalEvent<ClockworkEnchantActivatableComponent, GetItemActionsEvent>(OnEnchantActivatableGetActions);
        SubscribeLocalEvent<ClockworkEnchantActivatableComponent, ClockworkActivateEnchantActionEvent>(OnActivateEnchantAction);
        SubscribeLocalEvent<ClockworkEnchantActivatableComponent, UseInHandEvent>(OnEnchantActivatableUseInHand);

        SubscribeLocalEvent<ClockworkCultistComponent, MeleeHitEvent>(OnCultistMeleeHit);

        SubscribeLocalEvent<ClockworkRobeSpeedBuffComponent, InventoryRelayedEvent<RefreshMovementSpeedModifiersEvent>>(OnRobeSpeedRefreshModifiers);

        SubscribeLocalEvent<ClockworkArmorReflectEnchantComponent, ReflectedEvent>(OnCuirassReflected);

        SubscribeLocalEvent<ClockworkArmorAbsorbEnchantComponent, InventoryRelayedEvent<DamageModifyEvent>>(OnCuirassAbsorb);

        SubscribeLocalEvent<ClockworkCuirassHardenBuffComponent, InventoryRelayedEvent<DamageModifyEvent>>(OnHardenDamageModify);

        SubscribeLocalEvent<ClockworkGlovesStunhandEnchantComponent, MeleeHitEvent>(OnGlovesStunhandHit);
        SubscribeLocalEvent<ClockworkGlovesFireBuffComponent, MeleeHitEvent>(OnGlovesFireHit);
    }

    #region Активируемые зачарования экипировки

    private void OnEnchantActivatableGetActions(Entity<ClockworkEnchantActivatableComponent> ent, ref GetItemActionsEvent args)
    {
        args.AddAction(ref ent.Comp.ActionEntity, ent.Comp.Action);
    }

    private void OnActivateEnchantAction(Entity<ClockworkEnchantActivatableComponent> ent, ref ClockworkActivateEnchantActionEvent args)
    {
        if (args.Handled)
            return;

        if (TryActivateClothingEnchant(ent, args.Performer))
            args.Handled = true;
    }

    private void OnEnchantActivatableUseInHand(Entity<ClockworkEnchantActivatableComponent> ent, ref UseInHandEvent args)
    {
        if (args.Handled)
            return;

        if (TryActivateClothingEnchant(ent, args.User))
            args.Handled = true;
    }

    public bool CanActivateClothingEnchant(Entity<ClockworkEnchantActivatableComponent> ent, EntityUid user, bool quiet = false)
    {
        if (!_cultistQuery.HasComponent(user))
            return false;

        return true;
    }

    public bool TryActivateClothingEnchant(Entity<ClockworkEnchantActivatableComponent> ent, EntityUid user)
    {
        if (!CanActivateClothingEnchant(ent, user))
            return false;

        if (HasComp<ClockworkRobeInvisEnchantComponent>(ent.Owner))
        {
            if (HasComp<ClockworkRobeInvisBuffComponent>(ent.Owner))
                return false;

            EnsureComp<StealthComponent>(user);
            EnsureComp<StealthOnMoveComponent>(user);
            _stealth.SetVisibility(user, -1f);

            var buff = EnsureComp<ClockworkRobeInvisBuffComponent>(ent.Owner);
            buff.EndTime = _timing.CurTime + TimeSpan.FromSeconds(10);
            buff.Wearer = user;
            Dirty(ent.Owner, buff);

            _audio.PlayPredicted(SmokeSound, ent.Owner, user);
            _popup.PopupEntity(Loc.GetString("clockwork-robe-invis-active"), user, user);
            return true;
        }

        if (HasComp<ClockworkRobeSpeedEnchantComponent>(ent.Owner))
        {
            if (HasComp<ClockworkRobeSpeedBuffComponent>(ent.Owner))
                return false;

            var buff = EnsureComp<ClockworkRobeSpeedBuffComponent>(ent.Owner);
            buff.EndTime = _timing.CurTime + TimeSpan.FromSeconds(10);
            buff.Wearer = user;
            buff.SpeedModifier = 1.35f;
            Dirty(ent.Owner, buff);

            _movementSpeed.RefreshMovementSpeedModifiers(user);
            _audio.PlayPredicted(SparksSound, ent.Owner, user);
            _popup.PopupEntity(Loc.GetString("clockwork-robe-speed-active"), user, user);
            return true;
        }

        if (HasComp<ClockworkArmorHardenEnchantComponent>(ent.Owner))
        {
            if (HasComp<ClockworkCuirassHardenBuffComponent>(ent.Owner))
                return false;

            EnsureComp<UnremoveableComponent>(ent.Owner);
            _pointLight.SetEnabled(ent.Owner, true);
            _pointLight.SetColor(ent.Owner, Color.Red);
            _pointLight.SetRadius(ent.Owner, 1.5f);
            _pointLight.SetEnergy(ent.Owner, 1.5f);

            var buff = EnsureComp<ClockworkCuirassHardenBuffComponent>(ent.Owner);
            buff.EndTime = _timing.CurTime + TimeSpan.FromSeconds(12);
            Dirty(ent.Owner, buff);

            _audio.PlayPredicted(SparksSound, ent.Owner, user);
            _popup.PopupEntity(Loc.GetString("clockwork-cuirass-hardened"), user, user);
            return true;
        }

        if (HasComp<ClockworkGlovesFastpunchEnchantComponent>(ent.Owner))
        {
            if (HasComp<ClockworkGlovesFastpunchBuffComponent>(ent.Owner))
                return false;

            var originalRate = 1.5f;
            if (_meleeQuery.TryGetComponent(ent.Owner, out var melee))
            {
                originalRate = melee.AttackRate;
                melee.AttackRate = originalRate * 2f;
                Dirty(ent.Owner, melee);
            }

            var buff = EnsureComp<ClockworkGlovesFastpunchBuffComponent>(ent.Owner);
            buff.EndTime = _timing.CurTime + TimeSpan.FromSeconds(6);
            buff.OriginalAttackRate = originalRate;
            Dirty(ent.Owner, buff);

            _audio.PlayPredicted(SparksSound, ent.Owner, user);
            _popup.PopupEntity(Loc.GetString("clockwork-gloves-fastpunch-active"), user, user);
            return true;
        }

        if (HasComp<ClockworkGlovesFireEnchantComponent>(ent.Owner))
        {
            if (HasComp<ClockworkGlovesFireBuffComponent>(ent.Owner))
                return false;

            var buff = EnsureComp<ClockworkGlovesFireBuffComponent>(ent.Owner);
            buff.EndTime = _timing.CurTime + TimeSpan.FromSeconds(5);
            Dirty(ent.Owner, buff);

            _audio.PlayPredicted(SparksSound, ent.Owner, user);
            _popup.PopupEntity(Loc.GetString("clockwork-gloves-fire-active"), user, user);
            return true;
        }

        return false;
    }

    #endregion

    #region Роба

    private void OnCultistMeleeHit(Entity<ClockworkCultistComponent> cultist, ref MeleeHitEvent args)
    {
        if (_inventory.TryGetSlotEntity(cultist.Owner, "outerClothing", out var robe) &&
            TryComp<ClockworkRobeInvisBuffComponent>(robe, out var invisBuff))
        {
            EndRobeInvis((robe.Value, invisBuff));
        }
    }

    private void OnRobeSpeedRefreshModifiers(Entity<ClockworkRobeSpeedBuffComponent> ent, ref InventoryRelayedEvent<RefreshMovementSpeedModifiersEvent> args)
    {
        args.Args.ModifySpeed(ent.Comp.SpeedModifier, ent.Comp.SpeedModifier);
    }

    #endregion

    #region Кираса

    private void OnCuirassReflected(Entity<ClockworkArmorReflectEnchantComponent> ent, ref ReflectedEvent args)
    {
        _audio.PlayPvs(SparksSound, ent.Owner);
        _popup.PopupEntity(Loc.GetString("clockwork-cuirass-reflected"), ent.Owner);

        if (_activeEnchantQuery.TryGetComponent(ent.Owner, out var active))
            _enchant.DeductCharge((ent.Owner, active));
    }

    private void OnHardenDamageModify(Entity<ClockworkCuirassHardenBuffComponent> ent, ref InventoryRelayedEvent<DamageModifyEvent> args)
    {
        var dmg = args.Args.Damage;
        foreach (var type in new[] { "Blunt", "Slash", "Piercing", "Heat", "Shock" })
        {
            if (dmg.DamageDict.TryGetValue(type, out var val))
                dmg.DamageDict[type] = val * 0.2f;
        }
    }

    private void OnCuirassAbsorb(Entity<ClockworkArmorAbsorbEnchantComponent> ent, ref InventoryRelayedEvent<DamageModifyEvent> args)
    {
        args.Args.Damage = args.Args.Damage * 0f;

        _audio.PlayPvs(SparksSound, ent.Owner);
        _popup.PopupEntity(Loc.GetString("clockwork-cuirass-absorbed"), ent.Owner);

        if (_activeEnchantQuery.TryGetComponent(ent.Owner, out var active))
            _enchant.DeductCharge((ent.Owner, active));
    }

    #endregion

    #region Перчатки

    private void OnGlovesStunhandHit(Entity<ClockworkGlovesStunhandEnchantComponent> ent, ref MeleeHitEvent args)
    {
        if (args.HitEntities.Count == 0)
            return;

        var hitAny = false;
        foreach (var target in args.HitEntities)
        {
            if (_cultistQuery.HasComponent(target))
                continue;

            hitAny = true;
            _stun.TryAddParalyzeDuration(target, TimeSpan.FromSeconds(2));
            _stun.TryKnockdown(target, TimeSpan.FromSeconds(2), refresh: true);
            _stutter.DoStutter(target, TimeSpan.FromSeconds(2), refresh: true);

            _audio.PlayPvs(EGlovesSound, target);
            _popup.PopupEntity(Loc.GetString("clockwork-gloves-stunned"), target, args.User);
        }

        if (hitAny && _activeEnchantQuery.TryGetComponent(ent.Owner, out var active))
            _enchant.DeductCharge((ent.Owner, active), user: args.User);
    }

    private void OnGlovesFireHit(Entity<ClockworkGlovesFireBuffComponent> ent, ref MeleeHitEvent args)
    {
        if (args.HitEntities.Count == 0)
            return;

        foreach (var target in args.HitEntities)
        {
            if (_cultistQuery.HasComponent(target))
                continue;

            RaiseLocalEvent(new IgniteFactionEquipmentHostileEvent(target, 1.5f, args.User));
            _audio.PlayPvs(SparksSound, target);
            _popup.PopupEntity(Loc.GetString("clockwork-gloves-burned"), target, args.User);
        }
    }

    #endregion
}
