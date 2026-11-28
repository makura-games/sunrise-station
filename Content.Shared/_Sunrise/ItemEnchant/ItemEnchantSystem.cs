using Content.Shared._Sunrise.ClockworkCult;
using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared._Sunrise.Effects;
using Content.Shared._Sunrise.FactionWorkshop;
using Content.Shared._Sunrise.RadialSelector;
using Content.Shared.Actions;
using Content.Shared.Clothing.Components;
using Content.Shared.Clothing.EntitySystems;
using Content.Shared.DoAfter;
using Content.Shared.Examine;
using Content.Shared.Hands.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Interaction.Events;
using Content.Shared.Inventory;
using Content.Shared.Item;
using Content.Shared.Popups;
using Content.Shared.Stacks;
using Content.Shared.UserInterface;
using Content.Shared.Verbs;
using Content.Shared.Whitelist;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Containers;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.Manager;
using Robust.Shared.Utility;

namespace Content.Shared._Sunrise.ItemEnchant;

/// <summary>
/// Базовый модуль <see cref="ItemEnchantSystem"/>: управляет зачарованием предметов, радиальными меню выбора,
/// учётом зарядов, интеграцией с аурой Мидаса и расчётом стоимости и длительности каста.
/// </summary>
public sealed partial class ItemEnchantSystem : EntitySystem
{
    [Dependency] private IComponentFactory _factory = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private ISerializationManager _seriMan = default!;
    [Dependency] private INetManager _net = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private EntityWhitelistSystem _whitelist = default!;
    [Dependency] private SharedUserInterfaceSystem _ui = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedItemSystem _item = default!;
    [Dependency] private ClothingSystem _clothing = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private SharedStackSystem _stack = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private SharedSunriseExpandingWaveSystem _expandingWave = default!;

    [Dependency] private EntityQuery<TransformComponent> _xformQuery = default!;
    [Dependency] private EntityQuery<EnchantableItemComponent> _enchantableQuery = default!;
    [Dependency] private EntityQuery<ActiveItemEnchantComponent> _activeEnchantQuery = default!;
    [Dependency] private EntityQuery<ClockworkStructureComponent> _clockworkStructureQuery = default!;
    [Dependency] private EntityQuery<ClockworkCultistComponent> _cultistQuery = default!;
    [Dependency] private EntityQuery<ClockworkAnimalComponent> _clockworkAnimalQuery = default!;
    [Dependency] private EntityQuery<HeartOfRatvarComponent> _heartQuery = default!;
    [Dependency] private EntityQuery<MetaDataComponent> _metaQuery = default!;

    private static readonly SpriteSpecifier.Rsi MidasIconSpecifier =
        new(new ResPath("/Textures/_Sunrise/ClockworkCult/Interface/actions_clockwork.rsi"), "hand");

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<ItemEnchanterComponent, InteractUsingEvent>(OnInteractUsing);
        SubscribeLocalEvent<ItemEnchanterComponent, ItemEnchantDoAfterEvent>(OnDoAfter);

        SubscribeLocalEvent<ClockworkCultistComponent, ClockworkPrepareMagicActionEvent>(OnPrepareMagicAction);

        SubscribeLocalEvent<ActiveItemEnchantComponent, ExaminedEvent>(OnActiveEnchantExamined);
        SubscribeLocalEvent<ActiveItemEnchantComponent, GetVerbsEvent<ActivationVerb>>(OnActiveEnchantGetVerbs);

        SubscribeLocalEvent<UserInterfaceComponent, RadialSelectorSelectedMessage>(OnRadialSelectorSelected);

        SubscribeLocalEvent<EnchantableItemComponent, DroppedEvent>(OnEnchantableDropped);
        SubscribeLocalEvent<EnchantableItemComponent, EntGotInsertedIntoContainerMessage>(OnEnchantableInsertedIntoContainer);
        SubscribeLocalEvent<EnchantableItemComponent, ClockworkEnchantDoAfterEvent>(OnEnchantDoAfter);
        SubscribeLocalEvent<ClockworkCultistComponent, ClockworkMidasDoAfterEvent>(OnMidasDoAfter);

        InitializeMidas();
        InitializeSlab();
        InitializeShard();
    }

    #region Event Handlers

    private void OnPrepareMagicAction(EntityUid uid, ClockworkCultistComponent comp, ClockworkPrepareMagicActionEvent args)
    {
        if (args.Handled)
            return;

        var uiSource = args.Action.Owner.IsValid() ? args.Action.Owner : uid;

        if (TryPrepareMagic((uid, comp), uiSource))
            args.Handled = true;
    }

    private void OnRadialSelectorSelected(EntityUid uid, UserInterfaceComponent comp, RadialSelectorSelectedMessage args)
    {
        // Игнорируем сообщения от чужих UI-ключей (например, Teleport/Disguise у плиты).
        if (!Equals(args.UiKey, RadialSelectorUiKey.Key))
            return;

        if (!_cultistQuery.HasComponent(args.Actor))
        {
            _ui.CloseUi(uid, RadialSelectorUiKey.Key, args.Actor);
            return;
        }

        if (args.SelectedId == "midas_touch")
        {
            _ui.CloseUi(uid, RadialSelectorUiKey.Key, args.Actor);
            StartMidasChanneling(args.Actor);
            return;
        }

        if (args.SelectedId.StartsWith("item|"))
        {
            var netEntityStr = args.SelectedId["item|".Length..];
            if (NetEntity.TryParse(netEntityStr, out var netItem) && TryGetEntity(netItem, out var targetUid))
            {
                var target = targetUid.Value;
                if (_enchantableQuery.TryGetComponent(target, out var enchantable))
                {
                    if (!IsItemAccessibleForEnchant(target, args.Actor))
                    {
                        _ui.CloseUi(uid, RadialSelectorUiKey.Key, args.Actor);
                        _popup.PopupEntity(Loc.GetString("item-enchant-must-hold"), target, args.Actor);
                        return;
                    }

                    OpenEnchantSelectionMenu(uid, (target, enchantable), args.Actor);
                    return;
                }
            }

            _ui.CloseUi(uid, RadialSelectorUiKey.Key, args.Actor);
            return;
        }

        if (args.SelectedId.StartsWith("enchant|"))
        {
            _ui.CloseUi(uid, RadialSelectorUiKey.Key, args.Actor);

            var parts = args.SelectedId.Split('|');
            if (parts.Length == 3 && NetEntity.TryParse(parts[1], out var netItem) && TryGetEntity(netItem, out var targetUid))
            {
                var target = targetUid.Value;
                if (_enchantableQuery.TryGetComponent(target, out var enchantable))
                {
                    StartEnchantingItem(args.Actor, (target, enchantable), parts[2]);
                }
            }
        }
    }

    private void OnEnchantableDropped(EntityUid uid, EnchantableItemComponent comp, DroppedEvent args)
    {
        CloseEnchantMenusForItem(uid, args.User);
    }

    private void OnEnchantableInsertedIntoContainer(Entity<EnchantableItemComponent> ent, ref EntGotInsertedIntoContainerMessage args)
    {
        // Если предмет убрали не в инвентарь/руку культиста (например, в ящик или шкаф), закрываем открытое меню чар и на предмете, и на экшенах.
        if (!_cultistQuery.HasComponent(args.Container.Owner))
            CloseEnchantMenusForItem(ent.Owner);
    }

    private void CloseEnchantMenusForItem(EntityUid itemUid, EntityUid? user = null)
    {
        if (user != null)
        {
            _ui.CloseUi(itemUid, RadialSelectorUiKey.Key, user.Value);
            foreach (var (actionUid, _) in _actions.GetActions(user.Value))
            {
                if (_ui.HasUi(actionUid, RadialSelectorUiKey.Key))
                    _ui.CloseUi(actionUid, RadialSelectorUiKey.Key, user.Value);
            }

            return;
        }

        _ui.CloseUi(itemUid, RadialSelectorUiKey.Key);

        var cultists = EntityQueryEnumerator<ClockworkCultistComponent>();
        while (cultists.MoveNext(out var cultistUid, out var cultistComp))
        {
            if (cultistComp.PrepareMagicAction is { } actionUid && _ui.HasUi(actionUid, RadialSelectorUiKey.Key))
                _ui.CloseUi(actionUid, RadialSelectorUiKey.Key);
        }
    }

    private void OnEnchantDoAfter(Entity<EnchantableItemComponent> ent, ref ClockworkEnchantDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled)
            return;

        if (TryApplyEnchant(ent, args.EnchantId, args.User))
            args.Handled = true;
    }

    private void OnActiveEnchantExamined(Entity<ActiveItemEnchantComponent> ent, ref ExaminedEvent args)
    {
        var enchantName = ent.Comp.EnchantId.Id;
        if (_proto.TryIndex<ItemEnchantPrototype>(ent.Comp.EnchantId, out var enchantProto))
            enchantName = Loc.TryGetString(enchantProto.Name, out var locName) ? locName : enchantProto.Name;

        args.PushMarkup(Loc.GetString("clockwork-enchant-examined",
            ("enchant", enchantName),
            ("charges", ent.Comp.RemainingCharges),
            ("maxCharges", ent.Comp.MaxCharges)));
    }

    private void OnActiveEnchantGetVerbs(Entity<ActiveItemEnchantComponent> ent, ref GetVerbsEvent<ActivationVerb> args)
    {
        if (!args.CanAccess || !args.CanInteract)
            return;

        var user = args.User;
        args.Verbs.Add(new ActivationVerb
        {
            Text = Loc.GetString("clockwork-disenchant-verb"),
            Icon = new SpriteSpecifier.Texture(new ResPath("/Textures/Interface/VerbIcons/delete.svg.192dpi.png")),
            Act = () =>
            {
                TryDisenchant(ent, user);
            },
            Priority = -1,
        });
    }

    private void OnInteractUsing(Entity<ItemEnchanterComponent> enchanter, ref InteractUsingEvent args)
    {
        if (args.Handled)
            return;

        if (!_enchantableQuery.TryGetComponent(args.Used, out var enchantable))
            return;

        if (!CanStartEnchanting(enchanter, (args.Used, enchantable), args.User))
            return;

        StartEnchanting(enchanter, (args.Used, enchantable), args.User);
        args.Handled = true;
    }

    private void OnDoAfter(Entity<ItemEnchanterComponent> enchanter, ref ItemEnchantDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled || args.Target == null)
            return;

        if (!_enchantableQuery.TryGetComponent(args.Target.Value, out var enchantable))
            return;

        if (TryApplyEnchant((args.Target.Value, enchantable), enchanter.Comp.Enchant, args.User))
        {
            if (enchanter.Comp.ConsumeOnUse && _net.IsServer)
                QueueDel(enchanter.Owner);
        }

        args.Handled = true;
    }

    #endregion

    #region Main Logic

    /// <summary>
    /// Проверяет, может ли культист использовать действие «Подготовить магию культа» (развеять ауру Мидаса или открыть меню магии).
    /// </summary>
    public bool CanPrepareMagic(Entity<ClockworkCultistComponent?> ent, bool quiet = false)
    {
        if (!_cultistQuery.Resolve(ent, ref ent.Comp, false))
            return false;

        if (_scarabQuery.HasComponent(ent.Owner))
            return false;

        if (TryGetHeldMidasAura(ent.Owner, out _))
            return true;

        var items = GetEnchantableItems(ent.Owner);
        var canMidas = CanUseMidasTouch(ent.Owner);
        var hasHeartNear = IsHeartNear(ent.Owner);

        if (items.Count == 0 && !canMidas && !hasHeartNear)
        {
            if (!quiet && _net.IsServer)
                _popup.PopupEntity(Loc.GetString("clockwork-magic-no-items"), ent.Owner, ent.Owner);
            return false;
        }

        return true;
    }

    /// <summary>
    /// Развеивает активную ауру Мидаса в руке или открывает радиальное меню заводной магии.
    /// </summary>
    public bool TryPrepareMagic(Entity<ClockworkCultistComponent?> ent, EntityUid uiSource)
    {
        if (!_cultistQuery.Resolve(ent, ref ent.Comp, false))
            return false;

        if (!CanPrepareMagic((ent.Owner, ent.Comp)))
            return false;

        return PrepareMagic((ent.Owner, ent.Comp), uiSource);
    }

    private bool PrepareMagic(Entity<ClockworkCultistComponent> ent, EntityUid uiSource)
    {
        // Если в руке уже есть активная аура Мидаса — развеиваем её.
        if (TryGetHeldMidasAura(ent.Owner, out var held))
        {
            if (_net.IsServer)
            {
                QueueDel(held);
                _popup.PopupEntity(Loc.GetString("clockwork-midas-dispelled"), ent.Owner, ent.Owner);
            }

            return true;
        }

        // Если в активной руке уже есть зачаровываемый предмет — сразу открываем его меню чар.
        if (_hands.TryGetActiveItem(ent.Owner, out var activeItem)
            && _enchantableQuery.TryGetComponent(activeItem.Value, out var enchantable))
        {
            var targetUi = _ui.HasUi(activeItem.Value, RadialSelectorUiKey.Key) ? activeItem.Value : uiSource;
            OpenEnchantSelectionMenu(targetUi, (activeItem.Value, enchantable), ent.Owner);
            return true;
        }

        return TryOpenClockworkMagicMenu(uiSource, ent.Owner);
    }

    /// <summary>
    /// Открывает верхнеуровневое радиальное меню заводной магии со списком зачаровываемых предметов и касания Мидаса.
    /// </summary>
    public bool TryOpenClockworkMagicMenu(EntityUid uiSource, EntityUid user)
    {
        var items = GetEnchantableItems(user);
        var canMidas = CanUseMidasTouch(user);
        var hasHeartNear = IsHeartNear(user);

        if (items.Count == 0 && !canMidas && !hasHeartNear)
        {
            if (_net.IsServer)
                _popup.PopupEntity(Loc.GetString("clockwork-magic-no-items"), user, user);
            return false;
        }

        var entries = new List<RadialSelectorEntry>(items.Count + (canMidas ? 1 : 0));

        foreach (var item in items)
        {
            entries.Add(new RadialSelectorEntry(
                Id: $"item|{item.Entity}",
                Text: item.Name,
                PrototypeId: item.PrototypeId,
                KeepOpenOnSelect: true));
        }

        if (canMidas)
        {
            entries.Add(new RadialSelectorEntry(
                Id: "midas_touch",
                Text: Loc.GetString("clockwork-magic-midas-touch"),
                Icon: MidasIconSpecifier));
        }

        _ui.OpenUi(uiSource, RadialSelectorUiKey.Key, user);
        _ui.SetUiState(uiSource, RadialSelectorUiKey.Key, new RadialSelectorBuiState(entries));
        return true;
    }

    /// <summary>
    /// Открывает радиальное меню доступных чар для указанного предмета <paramref name="item"/>.
    /// </summary>
    public void OpenEnchantSelectionMenu(
        EntityUid uiSource,
        Entity<EnchantableItemComponent> item,
        EntityUid user)
    {
        EnchantableItemComponent? comp = item.Comp;
        if (!_enchantableQuery.Resolve(item.Owner, ref comp, false))
            return;

        var entries = GetAvailableEnchantEntriesForItem((item.Owner, comp), user);

        _ui.OpenUi(uiSource, RadialSelectorUiKey.Key, user);
        _ui.SetUiState(uiSource, RadialSelectorUiKey.Key, new RadialSelectorBuiState(entries));
    }

    /// <summary>
    /// Возвращает итоговую стоимость чар <paramref name="enchantId"/> в энергии культа для <paramref name="user"/>.
    /// </summary>
    public int GetEnchantCost(ProtoId<ItemEnchantPrototype> enchantId, EntityUid? user = null)
    {
        if (!_proto.TryIndex(enchantId, out var enchantProto))
            return 0;

        return CalculateCost(enchantProto.PowerCost, user);
    }

    /// <summary>
    /// Применяет глобальные модификаторы культа (пробуждение Ратвара, скидка раскрытия) к базовой стоимости.
    /// </summary>
    public int CalculateCost(int baseCost, EntityUid? user = null)
    {
        if (baseCost <= 0)
            return 0;

        var risenEv = new IsRatvarRisenEvent();
        RaiseLocalEvent(ref risenEv);
        if (risenEv.HasRisen)
            return 0;

        var cost = baseCost;

        if (user != null && HasComp<ClockworkRevealedComponent>(user.Value))
            cost = (int)(cost * 0.75f);

        return Math.Max(1, cost);
    }

    /// <summary>
    /// Возвращает эффективную задержку каста, уменьшая <paramref name="baseDelay"/> вдвое рядом с закреплённой структурой культа.
    /// </summary>
    public TimeSpan GetCastDelay(TimeSpan baseDelay, EntityUid user)
    {
        var delay = baseDelay;

        var userCoords = _transform.GetMapCoordinates(user);
        foreach (var ent in _lookup.GetEntitiesInRange(userCoords, 1.5f))
        {
            if (_clockworkStructureQuery.HasComponent(ent)
                && _xformQuery.TryGetComponent(ent, out var xform)
                && xform.Anchored
                && !_disguise.IsDisguised(ent))
            {
                delay = TimeSpan.FromSeconds(delay.TotalSeconds / 2.0);
                break;
            }
        }

        return delay;
    }

    /// <summary>
    /// Запускает DoAfter для наложения чар <paramref name="enchantId"/> на предмет <paramref name="item"/>.
    /// </summary>
    public void StartEnchantingItem(
        EntityUid user,
        Entity<EnchantableItemComponent> item,
        ProtoId<ItemEnchantPrototype> enchantId)
    {
        if (!CanEnchant(item, enchantId, user))
            return;

        if (!_proto.TryIndex(enchantId, out var enchantProto))
            return;

        var delay = GetCastDelay(enchantProto.CastDelay, user);

        var ev = new ClockworkEnchantDoAfterEvent(enchantId.Id, GetNetEntity(item.Owner));
        var doAfterArgs = new DoAfterArgs(EntityManager, user, delay, ev, item.Owner, target: item.Owner)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            NeedHand = false,
        };

        _popup.PopupEntity(Loc.GetString("clockwork-magic-start-cast", ("item", item.Owner)), user, user);
        _doAfter.TryStartDoAfter(doAfterArgs);
    }

    /// <summary>
    /// Проверяет без изменения состояния, можно ли наложить чары <paramref name="enchantId"/> на предмет <paramref name="item"/>.
    /// </summary>
    public bool CanEnchant(
        Entity<EnchantableItemComponent> item,
        ProtoId<ItemEnchantPrototype> enchantId,
        EntityUid? user = null,
        bool quiet = false)
    {
        EnchantableItemComponent? comp = item.Comp;
        if (!_enchantableQuery.Resolve(item.Owner, ref comp, false))
            return false;

        if (!_proto.TryIndex(enchantId, out _))
            return false;

        if (user != null && !IsItemAccessibleForEnchant(item.Owner, user.Value))
        {
            if (!quiet && _net.IsServer)
                _popup.PopupEntity(Loc.GetString("item-enchant-must-hold"), item.Owner, user.Value);
            return false;
        }

        if (comp.AllowedEnchants != null && !comp.AllowedEnchants.Contains(enchantId))
        {
            if (!quiet && user != null && _net.IsServer)
                _popup.PopupEntity(Loc.GetString("item-enchant-not-allowed"), item.Owner, user.Value);
            return false;
        }

        var cost = GetEnchantCost(enchantId, user);
        if (cost > 0)
        {
            var powerEv = new GetFactionWorkshopPowerEvent(comp.Faction);
            RaiseLocalEvent(ref powerEv);
            if (powerEv.UsesPower && powerEv.AvailablePower < cost)
            {
                if (!quiet && user != null && _net.IsServer)
                {
                    _popup.PopupEntity(
                        Loc.GetString("clockwork-not-enough-power", ("needed", cost), ("available", powerEv.AvailablePower)),
                        item.Owner,
                        user.Value);
                }
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// Накладывает чары <paramref name="enchantId"/> на предмет <paramref name="item"/>, списывая энергию и заменяя предыдущие чары.
    /// </summary>
    public bool TryApplyEnchant(
        Entity<EnchantableItemComponent> item,
        ProtoId<ItemEnchantPrototype> enchantId,
        EntityUid? user = null)
    {
        EnchantableItemComponent? comp = item.Comp;
        if (!_enchantableQuery.Resolve(item.Owner, ref comp, false))
            return false;

        if (!CanEnchant((item.Owner, comp), enchantId, user))
            return false;

        if (!_proto.TryIndex(enchantId, out var enchantProto))
            return false;

        if (!_net.IsServer)
            return true;

        var cost = GetEnchantCost(enchantId, user);
        if (cost > 0)
        {
            var powerEv = new GetFactionWorkshopPowerEvent(comp.Faction);
            RaiseLocalEvent(ref powerEv);
            if (powerEv.UsesPower)
            {
                var consumeEv = new TryConsumeFactionWorkshopPowerEvent(comp.Faction, cost);
                RaiseLocalEvent(ref consumeEv);
                if (!consumeEv.Success)
                    return false;
            }
        }

        if (_activeEnchantQuery.TryGetComponent(item.Owner, out var oldActive))
            TryDisenchant((item.Owner, oldActive), null);

        var activeComp = EnsureComp<ActiveItemEnchantComponent>(item.Owner);
        activeComp.EnchantId = enchantId;
        activeComp.RemainingCharges = enchantProto.Charges;
        activeComp.MaxCharges = enchantProto.Charges;

        if (TryComp<ItemComponent>(item.Owner, out var itemComp))
            activeComp.OriginalHeldPrefix = itemComp.HeldPrefix;
        if (TryComp<ClothingComponent>(item.Owner, out var clothingComp))
            activeComp.OriginalEquippedPrefix = clothingComp.EquippedPrefix;

        if (!string.IsNullOrEmpty(enchantProto.InhandPrefix))
        {
            _item.SetHeldPrefix(item.Owner, enchantProto.InhandPrefix);
            if (clothingComp != null)
                _clothing.SetEquippedPrefix(item.Owner, enchantProto.InhandPrefix);
        }

        foreach (var (name, data) in enchantProto.Components)
        {
            if (HasComp(item.Owner, data.Component.GetType()))
                continue;

            var addedComp = (Component)_factory.GetComponent(name);
            var temp = (object)addedComp;
            _seriMan.CopyTo(data.Component, ref temp);
            AddComp(item.Owner, (Component)temp!, overwrite: true);
            activeComp.AddedComponents.Add(name);
        }

        if (!string.IsNullOrEmpty(enchantProto.OverlayState))
        {
            EnsureComp<AppearanceComponent>(item.Owner);
            _appearance.SetData(item.Owner, ItemEnchantVisuals.OverlayState, enchantProto.OverlayState);
        }

        comp.AppliedEnchant = enchantId;
        Dirty(item.Owner, comp);
        Dirty(item.Owner, activeComp);

        if (enchantProto.ApplySound != null)
            _audio.PlayPvs(enchantProto.ApplySound, item.Owner);

        var ev = new ItemEnchantedEvent(user ?? item.Owner, enchantId);
        RaiseLocalEvent(item.Owner, ref ev);

        if (user != null)
        {
            _popup.PopupEntity(
                Loc.GetString("item-enchant-success", ("item", item.Owner), ("enchant", Loc.GetString(enchantProto.Name))),
                item.Owner,
                user.Value);
        }

        return true;
    }

    /// <summary>
    /// Снимает активные чары с предмета <paramref name="item"/>, восстанавливая префиксы спрайтов, оверлеи и динамические компоненты.
    /// </summary>
    public bool TryDisenchant(Entity<ActiveItemEnchantComponent> item, EntityUid? user = null)
    {
        if (!_net.IsServer)
            return true;

        ActiveItemEnchantComponent? comp = item.Comp;
        if (!_activeEnchantQuery.Resolve(item.Owner, ref comp, false))
            return false;

        if (_proto.TryIndex(comp.EnchantId, out var enchantProto) && enchantProto.RemoveSound != null)
            _audio.PlayPvs(enchantProto.RemoveSound, item.Owner);

        if (TryComp<ItemComponent>(item.Owner, out var itemComp))
            _item.SetHeldPrefix(item.Owner, comp.OriginalHeldPrefix);
        if (TryComp<ClothingComponent>(item.Owner, out var clothingComp))
            _clothing.SetEquippedPrefix(item.Owner, comp.OriginalEquippedPrefix);

        foreach (var name in comp.AddedComponents)
        {
            if (_factory.TryGetRegistration(name, out var registration))
                RemComp(item.Owner, registration.Type);
        }

        if (TryComp<AppearanceComponent>(item.Owner, out var appearance))
            _appearance.SetData(item.Owner, ItemEnchantVisuals.OverlayState, string.Empty, appearance);

        if (_enchantableQuery.TryGetComponent(item.Owner, out var enchantable))
        {
            enchantable.AppliedEnchant = null;
            Dirty(item.Owner, enchantable);
        }

        RemComp(item.Owner, comp);

        var ev = new ItemDisenchantedEvent(user ?? item.Owner);
        RaiseLocalEvent(item.Owner, ref ev);

        if (user != null)
        {
            _popup.PopupEntity(
                Loc.GetString("item-enchant-faded", ("item", item.Owner)),
                item.Owner,
                user.Value);
        }

        return true;
    }

    /// <summary>
    /// Списывает заряды с зачарованного предмета на сервере и снимает чары при исчерпании зарядов.
    /// </summary>
    public bool DeductCharge(Entity<ActiveItemEnchantComponent> item, int count = 1, EntityUid? user = null)
    {
        if (!_net.IsServer)
            return false;

        ActiveItemEnchantComponent? comp = item.Comp;
        if (!_activeEnchantQuery.Resolve(item.Owner, ref comp, false))
            return false;

        comp.RemainingCharges -= count;
        Dirty(item.Owner, comp);

        if (comp.RemainingCharges <= 0)
        {
            TryDisenchant((item.Owner, comp), user);
            return true;
        }

        return false;
    }

    /// <summary>
    /// Проверяет, может ли устаревший зачарователь начать зачарование предмета <paramref name="item"/> для <paramref name="user"/>.
    /// </summary>
    public bool CanStartEnchanting(
        Entity<ItemEnchanterComponent> enchanter,
        Entity<EnchantableItemComponent> item,
        EntityUid user,
        bool quiet = false)
    {
        if (enchanter.Comp.Whitelist != null && !_whitelist.IsValid(enchanter.Comp.Whitelist, user))
        {
            if (!quiet && _net.IsServer)
                _popup.PopupEntity(Loc.GetString("item-enchant-whitelist-fail"), enchanter.Owner, user);
            return false;
        }

        return CanEnchant(item, enchanter.Comp.Enchant, user, quiet);
    }

    /// <summary>
    /// Запускает DoAfter устаревшего зачарователя для наложения чар на предмет <paramref name="item"/>.
    /// </summary>
    public void StartEnchanting(
        Entity<ItemEnchanterComponent> enchanter,
        Entity<EnchantableItemComponent> item,
        EntityUid user)
    {
        var doAfterArgs = new DoAfterArgs(EntityManager, user, enchanter.Comp.DoAfterDelay, new ItemEnchantDoAfterEvent(), enchanter.Owner, target: item.Owner, used: enchanter.Owner)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            NeedHand = true,
        };

        _doAfter.TryStartDoAfter(doAfterArgs);
    }

    #endregion

    #region Helpers

    private List<(NetEntity Entity, string Name, string? PrototypeId)> GetEnchantableItems(EntityUid user)
    {
        var list = new List<(NetEntity Entity, string Name, string? PrototypeId)>();
        var seen = new HashSet<EntityUid>();

        foreach (var entity in _inventory.GetHandOrInventoryEntities(user))
        {
            if (_enchantableQuery.HasComponent(entity) && seen.Add(entity))
                list.Add(CreateItemEntry(entity));
        }

        var userCoords = _transform.GetMapCoordinates(user);
        foreach (var ent in _lookup.GetEntitiesInRange<HeartOfRatvarComponent>(userCoords, 2.5f))
        {
            if (ent.Comp.CurseDial || ent.Comp.Overheated)
                continue;

            if (_enchantableQuery.HasComponent(ent.Owner) && seen.Add(ent.Owner))
                list.Add(CreateItemEntry(ent.Owner));
        }

        return list;
    }

    private (NetEntity Entity, string Name, string? PrototypeId) CreateItemEntry(EntityUid uid)
    {
        var meta = _metaQuery.GetComponent(uid);
        var protoId = meta.EntityPrototype?.ID;

        return (GetNetEntity(uid), meta.EntityName, protoId);
    }

    private List<RadialSelectorEntry> GetAvailableEnchantEntriesForItem(
        Entity<EnchantableItemComponent> item,
        EntityUid user)
    {
        var list = new List<RadialSelectorEntry>();

        if (item.Comp.AllowedEnchants != null)
        {
            _activeEnchantQuery.TryGetComponent(item.Owner, out var activeEnchant);
            var isHeart = _heartQuery.HasComponent(item.Owner);

            var netItem = GetNetEntity(item.Owner);
            foreach (var enchantId in item.Comp.AllowedEnchants)
            {
                if (isHeart && activeEnchant != null && enchantId == activeEnchant.EnchantId)
                    continue;

                if (!_proto.TryIndex(enchantId, out var proto))
                    continue;

                var cost = GetEnchantCost(enchantId, user);
                var label = cost > 0
                    ? $"{Loc.GetString(proto.Name)} ({cost})"
                    : Loc.GetString(proto.Name);

                list.Add(new RadialSelectorEntry(
                    Id: $"enchant|{netItem}|{proto.ID}",
                    Text: label,
                    Icon: proto.Icon));
            }
        }

        return list;
    }

    private bool IsItemAccessibleForEnchant(EntityUid item, EntityUid user)
    {
        if (_hands.IsHolding(user, item))
            return true;

        foreach (var entity in _inventory.GetHandOrInventoryEntities(user))
        {
            if (entity == item)
                return true;
        }

        if (_heartQuery.TryGetComponent(item, out var heart)
            && !heart.CurseDial
            && !heart.Overheated
            && _xformQuery.TryGetComponent(user, out var userXform)
            && _xformQuery.TryGetComponent(item, out var itemXform)
            && _transform.InRange(userXform.Coordinates, itemXform.Coordinates, 2.5f))
        {
            return true;
        }

        return false;
    }

    private bool IsHeartNear(EntityUid user)
    {
        var userCoords = _transform.GetMapCoordinates(user);
        foreach (var ent in _lookup.GetEntitiesInRange<HeartOfRatvarComponent>(userCoords, 2.5f))
        {
            if (!ent.Comp.CurseDial && !ent.Comp.Overheated && _enchantableQuery.HasComponent(ent.Owner))
                return true;
        }
        return false;
    }

    #endregion
}
