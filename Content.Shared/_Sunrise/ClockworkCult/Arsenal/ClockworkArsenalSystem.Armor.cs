using Content.Shared._Sunrise.ClockworkCult.Arsenal.Components;
using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared._Sunrise.Events;
using Content.Shared._Sunrise.FactionEquipment;
using Content.Shared._Sunrise.ItemEnchant;
using Content.Shared.Actions;
using Content.Shared.Armor;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Damage.Systems;
using Content.Shared.FixedPoint;
using Content.Shared.Interaction.Components;
using Content.Shared.Interaction.Events;
using Content.Shared.Inventory;
using Content.Shared.Inventory.Events;
using Content.Shared.Movement.Systems;
using Content.Shared.Stealth.Components;
using Content.Shared.Weapons.Melee.Events;
using Content.Shared.Weapons.Ranged.Events;
using Content.Shared.Weapons.Reflect;
using Robust.Shared.Maths;

namespace Content.Shared._Sunrise.ClockworkCult.Arsenal;

public sealed partial class ClockworkArsenalSystem
{
    private const string GlovesSlot = "gloves";
    private const string OuterClothingSlot = "outerClothing";

    private void InitializeArmor()
    {
        SubscribeLocalEvent<ClockworkEnchantActivatableComponent, GetItemActionsEvent>(OnEnchantActivatableGetActions);
        SubscribeLocalEvent<ClockworkEnchantActivatableComponent, ItemEnchantedEvent>(OnEnchantActivatableEnchanted);
        SubscribeLocalEvent<ClockworkEnchantActivatableComponent, ComponentShutdown>(OnEnchantActivatableShutdown);
        SubscribeLocalEvent<ClockworkEnchantActivatableComponent, ClockworkActivateEnchantActionEvent>(OnActivateEnchantAction);
        SubscribeLocalEvent<ClockworkEnchantActivatableComponent, UseInHandEvent>(OnEnchantActivatableUseInHand);

        // Прерывание активных баффов при снятии, сбросе или дизенчанте.
        SubscribeLocalEvent<ClockworkRobeInvisBuffComponent, ComponentShutdown>(OnRobeInvisShutdown);
        SubscribeLocalEvent<ClockworkRobeInvisBuffComponent, GotUnequippedEvent>(OnRobeInvisUnequipped);
        SubscribeLocalEvent<ClockworkRobeInvisBuffComponent, DroppedEvent>(OnRobeInvisDropped);
        SubscribeLocalEvent<ClockworkRobeInvisBuffComponent, InventoryRelayedEvent<SelfBeforeGunShotEvent>>(OnRobeInvisBeforeGunShot);

        SubscribeLocalEvent<ClockworkRobeSpeedBuffComponent, ComponentShutdown>(OnRobeSpeedShutdown);
        SubscribeLocalEvent<ClockworkRobeSpeedBuffComponent, GotUnequippedEvent>(OnRobeSpeedUnequipped);
        SubscribeLocalEvent<ClockworkRobeSpeedBuffComponent, DroppedEvent>(OnRobeSpeedDropped);
        SubscribeLocalEvent<ClockworkRobeSpeedBuffComponent, InventoryRelayedEvent<RefreshMovementSpeedModifiersEvent>>(OnRobeSpeedRefreshModifiers);

        SubscribeLocalEvent<ClockworkCuirassHardenBuffComponent, ComponentStartup>(OnHardenStartup);
        SubscribeLocalEvent<ClockworkCuirassHardenBuffComponent, ComponentShutdown>(OnHardenShutdown);
        SubscribeLocalEvent<ClockworkCuirassHardenBuffComponent, GotUnequippedEvent>(OnHardenUnequipped);
        SubscribeLocalEvent<ClockworkCuirassHardenBuffComponent, DroppedEvent>(OnHardenDropped);

        SubscribeLocalEvent<ClockworkGlovesFastpunchBuffComponent, ComponentShutdown>(OnFastpunchShutdown);
        SubscribeLocalEvent<ClockworkGlovesFastpunchBuffComponent, GotUnequippedEvent>(OnFastpunchUnequipped);
        SubscribeLocalEvent<ClockworkGlovesFastpunchBuffComponent, DroppedEvent>(OnFastpunchDropped);

        SubscribeLocalEvent<ClockworkGlovesFireBuffComponent, ComponentShutdown>(OnGlovesFireShutdown);
        SubscribeLocalEvent<ClockworkGlovesFireBuffComponent, GotUnequippedEvent>(OnGlovesFireUnequipped);
        SubscribeLocalEvent<ClockworkGlovesFireBuffComponent, DroppedEvent>(OnGlovesFireDropped);

        SubscribeLocalEvent<EnchantableItemComponent, ItemDisenchantedEvent>(OnItemDisenchanted);

        // Кираса: пассивные чары Reflection и Absorb.
        SubscribeLocalEvent<ClockworkArmorReflectEnchantComponent, ItemEnchantedEvent>(OnCuirassReflectEnchanted);
        SubscribeLocalEvent<ClockworkArmorReflectEnchantComponent, ReflectedEvent>(OnCuirassReflected);
        SubscribeLocalEvent<ClockworkArmorReflectEnchantComponent, InventoryRelayedEvent<HitScanReflectAttemptEvent>>(
            OnCuirassHitscanReflected,
            after: [typeof(ReflectSystem)]);

        SubscribeLocalEvent<ClockworkArmorAbsorbEnchantComponent, InventoryRelayedEvent<DamageModifyEvent>>(OnCuirassAbsorb);

        // Перчатки и роба: хуки на носителе-культисте.
        SubscribeLocalEvent<ClockworkCultistComponent, MeleeAttackEvent>(OnCultistMeleeAttack);
        SubscribeLocalEvent<ClockworkCultistComponent, MeleeHitEvent>(OnCultistMeleeHit);
        SubscribeLocalEvent<ClockworkCultistComponent, GetMeleeAttackRateEvent>(OnCultistGetMeleeAttackRate);
    }

    #region Активируемые чары (Оружие, Роба, Кираса, Перчатки)

    private bool IsHandActivatableEnchant(EntityUid uid)
    {
        return HasComp<ClockworkSwordSwordsmanEnchantComponent>(uid) ||
               HasComp<ClockworkBucklerFlashEnchantComponent>(uid);
    }

    private void OnEnchantActivatableGetActions(Entity<ClockworkEnchantActivatableComponent> ent, ref GetItemActionsEvent args)
    {
        // Для брони и перчаток (роба, кираса, рукавицы) не выдаём кнопку действия, пока предмет просто в руках.
        if (args.InHands && !IsHandActivatableEnchant(ent.Owner))
            return;

        var prevAction = ent.Comp.ActionEntity;
        args.AddAction(ref ent.Comp.ActionEntity, ent.Comp.Action);

        if (_net.IsServer && ent.Comp.ActionEntity != prevAction)
            Dirty(ent);
    }

    private void OnEnchantActivatableEnchanted(Entity<ClockworkEnchantActivatableComponent> ent, ref ItemEnchantedEvent args)
    {
        if (!_net.IsServer)
            return;

        // Если предмет уже надет на культиста (или в руках для меча/баклера),
        // сразу создаём и выдаём действие чары на панель без переэкипировки.
        var parent = Transform(ent.Owner).ParentUid;
        if (!_cultistQuery.HasComponent(parent))
            return;

        var isValidPlacement = IsHandActivatableEnchant(ent.Owner)
            ? _hands.IsHolding(parent, ent.Owner)
            : _clothing.IsEquipped(ent.Owner);

        if (!isValidPlacement)
            return;

        if (!_actionContainer.EnsureAction(ent.Owner, ref ent.Comp.ActionEntity, ent.Comp.Action) ||
            ent.Comp.ActionEntity is not { } actionId)
            return;

        Dirty(ent);
        _actions.GrantContainedAction(parent, ent.Owner, actionId);
    }

    private void OnEnchantActivatableShutdown(Entity<ClockworkEnchantActivatableComponent> ent, ref ComponentShutdown args)
    {
        if (ent.Comp.ActionEntity is not { } actionId)
            return;

        ent.Comp.ActionEntity = null;

        // Удаление действия и отсоединение от контейнера выполняем только на сервере,
        // чтобы клиент не дёргал DetachEntity/RemoveAction на сетевой сущности во время ApplyingState.
        if (!_net.IsServer || TerminatingOrDeleted(ent.Owner))
            return;

        _actionContainer.RemoveAction(actionId);

        if (Exists(actionId))
            QueueDel(actionId);
    }

    private void OnActivateEnchantAction(Entity<ClockworkEnchantActivatableComponent> ent, ref ClockworkActivateEnchantActionEvent args)
    {
        if (args.Handled)
            return;

        if (TryActivateItemEnchant(ent, args.Performer))
            args.Handled = true;
    }

    private void OnEnchantActivatableUseInHand(Entity<ClockworkEnchantActivatableComponent> ent, ref UseInHandEvent args)
    {
        if (args.Handled)
            return;

        if (TryActivateItemEnchant(ent, args.User))
            args.Handled = true;
    }

    public bool CanActivateItemEnchant(Entity<ClockworkEnchantActivatableComponent> ent, EntityUid user, bool quiet = false)
    {
        if (!_cultistQuery.HasComponent(user))
            return false;

        if (TryComp<ClockworkSwordSwordsmanEnchantComponent>(ent.Owner, out var swordsman))
            return CanActivateSwordsman((ent.Owner, swordsman), user, quiet);

        if (TryComp<ClockworkBucklerFlashEnchantComponent>(ent.Owner, out var flash))
            return CanActivateBucklerFlash((ent.Owner, flash), user, quiet);

        // Чара одежды или перчаток должна быть надета на самого активирующего культиста.
        if (!_clothing.IsEquipped(ent.Owner) || Transform(ent.Owner).ParentUid != user)
        {
            if (!quiet)
                _popup.PopupClient(Loc.GetString("clockwork-clothing-must-equip", ("item", ent.Owner)), user, user);
            return false;
        }

        if (HasComp<ClockworkRobeInvisEnchantComponent>(ent.Owner))
            return !_robeInvisBuffQuery.HasComponent(ent.Owner);

        if (HasComp<ClockworkRobeSpeedEnchantComponent>(ent.Owner))
            return !_robeSpeedBuffQuery.HasComponent(ent.Owner);

        if (HasComp<ClockworkArmorHardenEnchantComponent>(ent.Owner))
            return !_hardenBuffQuery.HasComponent(ent.Owner);

        if (HasComp<ClockworkGlovesFastpunchEnchantComponent>(ent.Owner))
            return !_fastpunchBuffQuery.HasComponent(ent.Owner);

        if (HasComp<ClockworkGlovesFireEnchantComponent>(ent.Owner))
            return !_fireBuffQuery.HasComponent(ent.Owner);

        return false;
    }

    public bool TryActivateItemEnchant(Entity<ClockworkEnchantActivatableComponent> ent, EntityUid user)
    {
        if (!CanActivateItemEnchant(ent, user))
            return false;

        return ActivateItemEnchant(ent, user);
    }

    private bool ActivateItemEnchant(Entity<ClockworkEnchantActivatableComponent> ent, EntityUid user)
    {
        if (TryComp<ClockworkSwordSwordsmanEnchantComponent>(ent.Owner, out var swordsman))
        {
            ActivateSwordsman((ent.Owner, swordsman), user);
            return true;
        }

        if (TryComp<ClockworkBucklerFlashEnchantComponent>(ent.Owner, out var flash))
        {
            ActivateBucklerFlash((ent.Owner, flash), user);
            return true;
        }

        if (HasComp<ClockworkRobeInvisEnchantComponent>(ent.Owner))
        {
            EnsureComp<UnremoveableComponent>(ent.Owner);
            var hadStealth = _stealthQuery.HasComponent(user);
            var stealth = EnsureComp<StealthComponent>(user);
            _stealth.SetEnabled(user, true, stealth);
            _stealth.SetVisibility(user, -1f, stealth);

            var buff = EnsureComp<ClockworkRobeInvisBuffComponent>(ent.Owner);
            buff.EndTime = _timing.CurTime + TimeSpan.FromSeconds(10);
            buff.Wearer = user;
            buff.AddedStealth = !hadStealth;
            Dirty(ent.Owner, buff);

            _audio.PlayPredicted(SmokeSound, ent.Owner, user);
            _popup.PopupClient(Loc.GetString("clockwork-robe-invis-active"), user, user);
            return true;
        }

        if (HasComp<ClockworkRobeSpeedEnchantComponent>(ent.Owner))
        {
            EnsureComp<UnremoveableComponent>(ent.Owner);

            var buff = EnsureComp<ClockworkRobeSpeedBuffComponent>(ent.Owner);
            buff.EndTime = _timing.CurTime + TimeSpan.FromSeconds(8);
            buff.Wearer = user;
            buff.SpeedModifier = 1.35f;
            Dirty(ent.Owner, buff);

            _movementSpeed.RefreshMovementSpeedModifiers(user);
            _audio.PlayPredicted(SwooshSound, ent.Owner, user);
            _popup.PopupClient(Loc.GetString("clockwork-robe-speed-active"), user, user);
            return true;
        }

        if (HasComp<ClockworkArmorHardenEnchantComponent>(ent.Owner))
        {
            EnsureComp<UnremoveableComponent>(ent.Owner);
            _pointLight.SetEnabled(ent.Owner, true);
            _pointLight.SetColor(ent.Owner, Color.Red);
            _pointLight.SetRadius(ent.Owner, 1.5f);
            _pointLight.SetEnergy(ent.Owner, 1.5f);

            var buff = EnsureComp<ClockworkCuirassHardenBuffComponent>(ent.Owner);
            buff.EndTime = _timing.CurTime + TimeSpan.FromSeconds(12);
            buff.Wearer = user;
            Dirty(ent.Owner, buff);

            _audio.PlayPredicted(ClashSound, ent.Owner, user);
            _popup.PopupClient(Loc.GetString("clockwork-cuirass-hardened"), user, user);
            return true;
        }

        if (HasComp<ClockworkGlovesFastpunchEnchantComponent>(ent.Owner))
        {
            EnsureComp<UnremoveableComponent>(ent.Owner);

            var buff = EnsureComp<ClockworkGlovesFastpunchBuffComponent>(ent.Owner);
            buff.EndTime = _timing.CurTime + TimeSpan.FromSeconds(6);
            buff.Wearer = user;
            buff.AttackRateMultiplier = 3f;
            Dirty(ent.Owner, buff);

            _audio.PlayPredicted(SmashSound, ent.Owner, user);
            _popup.PopupClient(Loc.GetString("clockwork-gloves-fastpunch-active"), user, user);
            return true;
        }

        if (HasComp<ClockworkGlovesFireEnchantComponent>(ent.Owner))
        {
            EnsureComp<UnremoveableComponent>(ent.Owner);

            var buff = EnsureComp<ClockworkGlovesFireBuffComponent>(ent.Owner);
            buff.EndTime = _timing.CurTime + TimeSpan.FromSeconds(5);
            buff.Wearer = user;
            buff.FireStacks = 1.5f;
            Dirty(ent.Owner, buff);

            _audio.PlayPredicted(SearSound, ent.Owner, user);
            _popup.PopupClient(Loc.GetString("clockwork-gloves-fire-active"), user, user);
            return true;
        }

        return false;
    }

    private void OnItemDisenchanted(Entity<EnchantableItemComponent> ent, ref ItemDisenchantedEvent args)
    {
        if (_swordsmanBuffQuery.TryGetComponent(ent.Owner, out var swordsman))
            EndSwordsmanBuff((ent.Owner, swordsman), deductCharge: false, notify: false);

        if (_robeInvisBuffQuery.TryGetComponent(ent.Owner, out var invis))
            EndRobeInvisBuff((ent.Owner, invis), deductCharge: false, notify: false);

        if (_robeSpeedBuffQuery.TryGetComponent(ent.Owner, out var speed))
            EndRobeSpeedBuff((ent.Owner, speed), deductCharge: false, notify: false);

        if (_hardenBuffQuery.TryGetComponent(ent.Owner, out var harden))
            EndCuirassHardenBuff((ent.Owner, harden), deductCharge: false, notify: false);

        if (_fastpunchBuffQuery.TryGetComponent(ent.Owner, out var fastpunch))
            EndGlovesFastpunchBuff((ent.Owner, fastpunch), deductCharge: false, notify: false);

        if (_fireBuffQuery.TryGetComponent(ent.Owner, out var fire))
            EndGlovesFireBuff((ent.Owner, fire), deductCharge: false, notify: false);
    }

    #endregion

    #region Роба

    private void OnRobeInvisShutdown(Entity<ClockworkRobeInvisBuffComponent> ent, ref ComponentShutdown args)
    {
        RemComp<UnremoveableComponent>(ent.Owner);

        if (_timing.ApplyingState)
            return;

        if (ent.Comp.Wearer is { } wearer && Exists(wearer))
        {
            if (ent.Comp.AddedStealth)
                RemComp<StealthComponent>(wearer);
        }
    }

    private void OnRobeInvisUnequipped(Entity<ClockworkRobeInvisBuffComponent> ent, ref GotUnequippedEvent args)
    {
        EndRobeInvisBuff(ent, deductCharge: true, notify: false);
    }

    private void OnRobeInvisDropped(Entity<ClockworkRobeInvisBuffComponent> ent, ref DroppedEvent args)
    {
        EndRobeInvisBuff(ent, deductCharge: true, notify: false);
    }

    private void OnRobeInvisBeforeGunShot(Entity<ClockworkRobeInvisBuffComponent> ent, ref InventoryRelayedEvent<SelfBeforeGunShotEvent> args)
    {
        if (args.Args.Cancelled)
            return;

        EndRobeInvisBuff(ent, deductCharge: true, notify: true);
    }

    private void OnRobeSpeedShutdown(Entity<ClockworkRobeSpeedBuffComponent> ent, ref ComponentShutdown args)
    {
        RemComp<UnremoveableComponent>(ent.Owner);

        if (ent.Comp.Wearer is { } wearer && Exists(wearer))
            _movementSpeed.RefreshMovementSpeedModifiers(wearer);
    }

    private void OnRobeSpeedUnequipped(Entity<ClockworkRobeSpeedBuffComponent> ent, ref GotUnequippedEvent args)
    {
        EndRobeSpeedBuff(ent, deductCharge: true, notify: false);
    }

    private void OnRobeSpeedDropped(Entity<ClockworkRobeSpeedBuffComponent> ent, ref DroppedEvent args)
    {
        EndRobeSpeedBuff(ent, deductCharge: true, notify: false);
    }

    private void OnRobeSpeedRefreshModifiers(Entity<ClockworkRobeSpeedBuffComponent> ent, ref InventoryRelayedEvent<RefreshMovementSpeedModifiersEvent> args)
    {
        if (ent.Comp.LifeStage >= ComponentLifeStage.Stopping)
            return;

        args.Args.ModifySpeed(ent.Comp.SpeedModifier, ent.Comp.SpeedModifier);
    }

    #endregion

    #region Кираса

    private void OnCuirassReflectEnchanted(Entity<ClockworkArmorReflectEnchantComponent> ent, ref ItemEnchantedEvent args)
    {
        // Если кираса зачарована прямо на теле культиста, сразу синхронизируем ReflectComponent.InRightPlace.
        if (_reflectQuery.TryGetComponent(ent.Owner, out var reflect))
        {
            reflect.InRightPlace = _clothing.IsEquipped(ent.Owner);
            Dirty(ent.Owner, reflect);
        }
    }

    private void OnCuirassReflected(Entity<ClockworkArmorReflectEnchantComponent> ent, ref ReflectedEvent args)
    {
        HandleCuirassReflected(ent.Owner);
    }

    internal void RecordCuirassHitscanReflectedBefore(EntityUid cuirass, bool reflectedBefore)
    {
        _hitscanReflectedBefore[cuirass] = reflectedBefore;
    }

    private void OnCuirassHitscanReflected(Entity<ClockworkArmorReflectEnchantComponent> ent, ref InventoryRelayedEvent<HitScanReflectAttemptEvent> args)
    {
        var wasReflectedBefore = _hitscanReflectedBefore.Remove(ent.Owner, out var prev) && prev;
        if (wasReflectedBefore || !args.Args.Reflected)
            return;

        HandleCuirassReflected(ent.Owner);
    }

    private void HandleCuirassReflected(EntityUid cuirass)
    {
        if (!_net.IsServer)
            return;

        var wearer = Transform(cuirass).ParentUid;
        var popupTarget = Exists(wearer) ? wearer : cuirass;

        _audio.PlayPvs(SparksSound, popupTarget);
        _popup.PopupEntity(Loc.GetString("clockwork-cuirass-reflected"), popupTarget, popupTarget);

        if (_activeEnchantQuery.TryGetComponent(cuirass, out var active))
            _enchant.DeductCharge((cuirass, active), user: wearer);
    }

    private void OnHardenStartup(Entity<ClockworkCuirassHardenBuffComponent> ent, ref ComponentStartup args)
    {
        if (!_armorQuery.TryGetComponent(ent.Owner, out var armor))
            return;

        // Сохраняем исходный DamageModifierSet без мутации прототипа; при повторном входе в PVS
        // на клиенте берём базовый сет из прототипа, чтобы не перезаписать его укреплённым.
        if (ent.Comp.OriginalModifiers == null)
        {
            if (_net.IsClient &&
                MetaData(ent.Owner).EntityPrototype is { } proto &&
                proto.TryComp<ArmorComponent>(out var protoArmor, EntityManager.ComponentFactory))
            {
                ent.Comp.OriginalModifiers = protoArmor.Modifiers;
            }
            else
            {
                ent.Comp.OriginalModifiers = armor.Modifiers;
            }
        }

        _armor.SetModifiers((ent.Owner, armor), CreateHardenModifierSet());
    }

    private void OnHardenShutdown(Entity<ClockworkCuirassHardenBuffComponent> ent, ref ComponentShutdown args)
    {
        RemComp<UnremoveableComponent>(ent.Owner);
        _pointLight.SetEnabled(ent.Owner, false);

        if (ent.Comp.OriginalModifiers != null && _armorQuery.TryGetComponent(ent.Owner, out var armor))
        {
            _armor.SetModifiers((ent.Owner, armor), ent.Comp.OriginalModifiers);
            ent.Comp.OriginalModifiers = null;
        }
    }

    private void OnHardenUnequipped(Entity<ClockworkCuirassHardenBuffComponent> ent, ref GotUnequippedEvent args)
    {
        EndCuirassHardenBuff(ent, deductCharge: true, notify: false);
    }

    private void OnHardenDropped(Entity<ClockworkCuirassHardenBuffComponent> ent, ref DroppedEvent args)
    {
        EndCuirassHardenBuff(ent, deductCharge: true, notify: false);
    }

    private DamageModifierSet CreateHardenModifierSet()
    {
        var set = new DamageModifierSet
        {
            Coefficients =
            {
                ["Blunt"] = 0.2f,
                ["Slash"] = 0.2f,
                ["Piercing"] = 0.3f,
                ["Heat"] = 0.2f,
                ["Shock"] = 0.4f,
            },
        };

        foreach (var proto in _proto.EnumeratePrototypes<DamageTypePrototype>())
        {
            set.Coefficients.TryAdd(proto.ID, 0f);
        }

        return set;
    }

    private void OnCuirassAbsorb(Entity<ClockworkArmorAbsorbEnchantComponent> ent, ref InventoryRelayedEvent<DamageModifyEvent> args)
    {
        var wearer = Transform(ent.Owner).ParentUid;
        if (!_cultistQuery.HasComponent(wearer))
            return;

        var dmg = args.Args.Damage;
        if (!dmg.AnyPositive() || dmg.GetTotal() <= FixedPoint2.Zero)
            return;

        // Поглощаем только реальный внешний удар/выстрел или боевой урон,
        // чтобы заряд Absorb не сгорал от лечения, удушья, яда или внутреннего кровотечения.
        var hasCombatDamage =
            (dmg.DamageDict.TryGetValue("Blunt", out var blunt) && blunt > FixedPoint2.Zero) ||
            (dmg.DamageDict.TryGetValue("Slash", out var slash) && slash > FixedPoint2.Zero) ||
            (dmg.DamageDict.TryGetValue("Piercing", out var piercing) && piercing > FixedPoint2.Zero) ||
            (dmg.DamageDict.TryGetValue("Heat", out var heat) && heat > FixedPoint2.Zero) ||
            (dmg.DamageDict.TryGetValue("Shock", out var shock) && shock > FixedPoint2.Zero);

        var isExternalOrigin = args.Args.Origin != null && args.Args.Origin != wearer;
        if (!isExternalOrigin && !hasCombatDamage)
            return;

        args.Args.Damage = dmg * 0f;

        if (!_net.IsServer)
            return;

        _audio.PlayPvs(SparksSound, wearer);
        _popup.PopupEntity(Loc.GetString("clockwork-cuirass-absorbed"), wearer, wearer);

        if (_activeEnchantQuery.TryGetComponent(ent.Owner, out var active))
            _enchant.DeductCharge((ent.Owner, active), user: wearer);
    }

    #endregion

    #region Перчатки и хуки на носителе-культисте

    private void OnFastpunchShutdown(Entity<ClockworkGlovesFastpunchBuffComponent> ent, ref ComponentShutdown args)
    {
        RemComp<UnremoveableComponent>(ent.Owner);
    }

    private void OnFastpunchUnequipped(Entity<ClockworkGlovesFastpunchBuffComponent> ent, ref GotUnequippedEvent args)
    {
        EndGlovesFastpunchBuff(ent, deductCharge: true, notify: false);
    }

    private void OnFastpunchDropped(Entity<ClockworkGlovesFastpunchBuffComponent> ent, ref DroppedEvent args)
    {
        EndGlovesFastpunchBuff(ent, deductCharge: true, notify: false);
    }

    private void OnGlovesFireShutdown(Entity<ClockworkGlovesFireBuffComponent> ent, ref ComponentShutdown args)
    {
        RemComp<UnremoveableComponent>(ent.Owner);
    }

    private void OnGlovesFireUnequipped(Entity<ClockworkGlovesFireBuffComponent> ent, ref GotUnequippedEvent args)
    {
        EndGlovesFireBuff(ent, deductCharge: true, notify: false);
    }

    private void OnGlovesFireDropped(Entity<ClockworkGlovesFireBuffComponent> ent, ref DroppedEvent args)
    {
        EndGlovesFireBuff(ent, deductCharge: true, notify: false);
    }

    private void OnCultistGetMeleeAttackRate(Entity<ClockworkCultistComponent> cultist, ref GetMeleeAttackRateEvent args)
    {
        // Ускорение перчаток действует строго при безоружных атаках носителя.
        if (args.Weapon != cultist.Owner)
            return;

        if (!_inventory.TryGetSlotEntity(cultist.Owner, GlovesSlot, out var gloves) ||
            !_fastpunchBuffQuery.TryGetComponent(gloves.Value, out var buff))
            return;

        args.Multipliers *= buff.AttackRateMultiplier;
    }

    private void BreakRobeCamouflage(EntityUid cultist)
    {
        if (_inventory.TryGetSlotEntity(cultist, OuterClothingSlot, out var robe) &&
            _robeInvisBuffQuery.TryGetComponent(robe.Value, out var invisBuff))
        {
            EndRobeInvisBuff((robe.Value, invisBuff), deductCharge: true, notify: true);
        }
    }

    private void OnCultistMeleeAttack(Entity<ClockworkCultistComponent> cultist, ref MeleeAttackEvent args)
    {
        // Любая атака ближнего боя (включая удар оружием в руках) прерывает камуфляж робы.
        BreakRobeCamouflage(cultist.Owner);
    }

    private void OnCultistMeleeHit(Entity<ClockworkCultistComponent> cultist, ref MeleeHitEvent args)
    {
        if (!args.IsHit || args.HitEntities.Count == 0)
            return;

        // Прерываем камуфляж робы при успешном ударе.
        BreakRobeCamouflage(cultist.Owner);

        // Чары перчаток срабатывают только при безоружной атаке руками самого культиста.
        if (args.Weapon != cultist.Owner)
            return;

        if (!_inventory.TryGetSlotEntity(cultist.Owner, GlovesSlot, out var gloves))
            return;

        if (!_net.IsServer)
            return;

        if (HasComp<ClockworkGlovesStunhandEnchantComponent>(gloves.Value))
        {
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
                    _stun.TryAddParalyzeDuration(target, TimeSpan.FromSeconds(5), visualized: true);
                    _stun.TryKnockdown(target, TimeSpan.FromSeconds(5), refresh: true, force: true);
                    _stutter.DoStutter(target, TimeSpan.FromSeconds(5), refresh: true);

                    _audio.PlayPvs(EGlovesSound, target);
                    _popup.PopupEntity(Loc.GetString("clockwork-gloves-stunned"), target, args.User);
                }

                if (_activeEnchantQuery.TryGetComponent(gloves.Value, out var active))
                    _enchant.DeductCharge((gloves.Value, active), user: args.User);

                break;
            }
        }

        if (_fireBuffQuery.TryGetComponent(gloves.Value, out var fireBuff))
        {
            foreach (var target in args.HitEntities)
            {
                if (_cultistQuery.HasComponent(target) || !_mobStateQuery.HasComponent(target))
                    continue;

                RaiseLocalEvent(new IgniteFactionEquipmentHostileEvent(target, fireBuff.FireStacks, args.User));
                _audio.PlayPvs(SearSound, target);
                _popup.PopupEntity(Loc.GetString("clockwork-gloves-burned"), target, args.User);
            }
        }
    }

    #endregion
}

/// <summary>
/// Captures <see cref="HitScanReflectAttemptEvent.Reflected"/> before <see cref="ReflectSystem"/> processes the cuirass,
/// so charges are not deducted when another item (e.g. a buckler) already reflected the beam.
/// </summary>
public sealed partial class ClockworkCuirassPreReflectSystem : EntitySystem
{
    [Dependency] private ClockworkArsenalSystem _arsenal = default!;
    [Dependency] private EntityQuery<ClockworkArmorReflectEnchantComponent> _reflectEnchantQuery = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<EnchantableItemComponent, InventoryRelayedEvent<HitScanReflectAttemptEvent>>(
            OnBeforeHitscanReflected,
            before: [typeof(ReflectSystem)]);
    }

    private void OnBeforeHitscanReflected(Entity<EnchantableItemComponent> ent, ref InventoryRelayedEvent<HitScanReflectAttemptEvent> args)
    {
        if (!_reflectEnchantQuery.HasComponent(ent.Owner))
            return;

        _arsenal.RecordCuirassHitscanReflectedBefore(ent.Owner, args.Args.Reflected);
    }
}
