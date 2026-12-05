using Content.Shared._Sunrise.ItemEnchant;
using Content.Shared._Sunrise.ClockworkCult;
using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared._Sunrise.Effects;
using Content.Shared.GameTicking;
using Content.Shared.EntityEffects;
using Content.Shared.EntityEffects.Effects;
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
using Robust.Shared.Map;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.Manager;

namespace Content.Shared._Sunrise.ClockworkCult.ItemEnchant;

/// <summary>
/// Базовый модуль <see cref="ClockworkItemEnchantSystem"/>: управляет зачарованием предметов, радиальными меню выбора,
/// учётом зарядов, интеграцией с аурой Мидаса и расчётом стоимости и длительности каста.
/// </summary>
public sealed partial class ClockworkItemEnchantSystem : EntitySystem
{
    [Dependency] private SharedEntityEffectsSystem _effects = default!;
    [Dependency] private ItemEnchantSystem _enchant = default!;
    [Dependency] private RadialSelectorSystem _selector = default!;
    [Dependency] private IComponentFactory _factory = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private ISerializationManager _seriMan = default!;
    [Dependency] private INetManager _net = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedUserInterfaceSystem _ui = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedItemSystem _item = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private SharedStackSystem _stack = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private SharedSunriseExpandingWaveSystem _expandingWave = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;

    [Dependency] private EntityQuery<TransformComponent> _xformQuery = default!;
    [Dependency] private EntityQuery<EnchantableItemComponent> _enchantableQuery = default!;
    [Dependency] private EntityQuery<ActiveItemEnchantComponent> _activeEnchantQuery = default!;
    [Dependency] private EntityQuery<ClockworkStructureComponent> _clockworkStructureQuery = default!;
    [Dependency] private EntityQuery<ClockworkCultistComponent> _cultistQuery = default!;
    [Dependency] private EntityQuery<HeartOfRatvarComponent> _heartQuery = default!;
    [Dependency] private EntityQuery<MetaDataComponent> _metaQuery = default!;

    private readonly Dictionary<(EntityUid Source, EntityUid User), EnchantMenuSession> _menus = new();

    private sealed record EnchantMenuSession(EntityUid? Item, Dictionary<string, EnchantMenuChoice> Entries);
    private abstract record EnchantMenuChoice;
    private sealed record PrepareMidasChoice : EnchantMenuChoice;
    private sealed record SelectItemChoice(EntityUid Item) : EnchantMenuChoice;
    private sealed record EnchantItemChoice(EntityUid Item, ProtoId<ItemEnchantPrototype> Enchant) : EnchantMenuChoice;

    // Верхние границы растут при появлении компонентов; удаление источника может лишь расширить запрос.
    private float _maxStructureBonusRadius;
    private float _maxHeartEnchantRange;
    private ulong _nextMenuEntryId;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<ItemEnchantAccessEvent>(OnEnchantAccess);
        SubscribeLocalEvent<ItemEnchantCostEvent>(OnEnchantCost);

        SubscribeLocalEvent<ClockworkCultistComponent, ClockworkPrepareMagicActionEvent>(OnPrepareMagicAction);



        SubscribeLocalEvent<UserInterfaceComponent, RadialSelectorSelectedMessage>(OnRadialSelectorSelected);

        SubscribeLocalEvent<EnchantableItemComponent, DroppedEvent>(OnEnchantableDropped);
        SubscribeLocalEvent<EnchantableItemComponent, EntGotInsertedIntoContainerMessage>(OnEnchantableInsertedIntoContainer);
        SubscribeLocalEvent<EnchantableItemComponent, ClockworkEnchantDoAfterEvent>(OnEnchantDoAfter);
        SubscribeLocalEvent<ClockworkCultistComponent, ClockworkMidasDoAfterEvent>(OnMidasDoAfter);

        SubscribeLocalEvent<UserInterfaceComponent, BoundUIClosedEvent>(OnEnchantMenuClosed);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ =>
        {
            _menus.Clear();
            _slabMenus.Clear();
        });
        SubscribeLocalEvent<ClockworkStructureComponent, ComponentStartup>(OnStructureStartup);
        SubscribeLocalEvent<HeartOfRatvarComponent, ComponentInit>(OnHeartInit);

        InitializeMidas();
        InitializeSlab();
        InitializeShard();
    }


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
        if (!Equals(args.UiKey, RadialSelectorUiKey.Key)
            || !_menus.TryGetValue((uid, args.Actor), out var menu)
            || !menu.Entries.TryGetValue(args.SelectedId, out var choice))
            return;

        if (!_cultistQuery.HasComponent(args.Actor))
        {
            _ui.CloseUi(uid, RadialSelectorUiKey.Key, args.Actor);
            return;
        }

        if (choice is PrepareMidasChoice)
        {
            _ui.CloseUi(uid, RadialSelectorUiKey.Key, args.Actor);
            StartMidasChanneling(args.Actor);
            return;
        }

        if (choice is SelectItemChoice selected && _enchantableQuery.TryComp(selected.Item, out var item))
        {
            if (!IsItemAccessibleForEnchant(selected.Item, args.Actor))
            {
                _ui.CloseUi(uid, RadialSelectorUiKey.Key, args.Actor);
                _popup.PopupEntity(Loc.GetString("item-enchant-must-hold"), selected.Item, args.Actor);
                return;
            }
            OpenEnchantSelectionMenu(uid, (selected.Item, item), args.Actor);
            return;
        }

        _ui.CloseUi(uid, RadialSelectorUiKey.Key, args.Actor);
        if (choice is EnchantItemChoice enchant && _enchantableQuery.TryComp(enchant.Item, out var enchantable))
        {
            StartEnchantingItem(args.Actor, (enchant.Item, enchantable), enchant.Enchant);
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
        var closing = new List<(EntityUid Source, EntityUid User)>();
        foreach (var (key, session) in _menus)
        {
            if ((user == null || key.User == user) &&
                MenuReferencesItem(session, itemUid))
                closing.Add(key);
        }

        foreach (var key in closing)
        {
            _menus.Remove(key);
            _ui.CloseUi(key.Source, RadialSelectorUiKey.Key, key.User);
        }
    }

    private static bool MenuReferencesItem(EnchantMenuSession session, EntityUid item)
    {
        if (session.Item == item)
            return true;
        foreach (var choice in session.Entries.Values)
        {
            if (choice is SelectItemChoice selected && selected.Item == item)
                return true;
        }
        return false;
    }

    private void OnEnchantMenuClosed(Entity<UserInterfaceComponent> ent, ref BoundUIClosedEvent args)
    {
        if (Equals(args.UiKey, RadialSelectorUiKey.Key))
            _menus.Remove((ent.Owner, args.Actor));
        else if (args.UiKey is ClockworkMagicUiKey key)
            _slabMenus.Remove((ent.Owner, args.Actor, key));
    }

    private void SetEnchantMenu(EntityUid source, EntityUid user, EntityUid? item,
        List<RadialSelectorEntry> entries, Dictionary<string, EnchantMenuChoice> choices)
    {
        _menus[(source, user)] = new EnchantMenuSession(item, choices);
        _selector.SetPersonalEntries(source, user, entries);
        _ui.OpenUi(source, RadialSelectorUiKey.Key, user);
    }

    private string AddMenuChoice<TChoice>(Dictionary<string, TChoice> choices, TChoice choice)
    {
        var id = (++_nextMenuEntryId).ToString(System.Globalization.CultureInfo.InvariantCulture);
        choices.Add(id, choice);
        return id;
    }

    private void OnStructureStartup(Entity<ClockworkStructureComponent> ent, ref ComponentStartup args)
    {
        if (float.IsFinite(ent.Comp.BonusRadius))
            _maxStructureBonusRadius = Math.Max(_maxStructureBonusRadius, ent.Comp.BonusRadius);
    }

    private void OnHeartInit(Entity<HeartOfRatvarComponent> ent, ref ComponentInit args)
        => TrackHeartRange(ent.Comp);

    private void TrackHeartRange(HeartOfRatvarComponent heart)
    {
        if (float.IsFinite(heart.EnchantInteractionRange))
            _maxHeartEnchantRange = Math.Max(_maxHeartEnchantRange, heart.EnchantInteractionRange);
    }

    private void OnEnchantDoAfter(Entity<EnchantableItemComponent> ent, ref ClockworkEnchantDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled)
            return;

        if (!_cultistQuery.HasComponent(args.User))
            return;

        SendInstantPreparationStart(args, GetEnchantPreparationMessage(ent));
        if (!_enchant.TryApplyEnchant(ent, args.EnchantId, args.User, showSuccessPopup: false))
            return;

        args.Handled = true;
        if (_net.IsServer && !_heartQuery.HasComponent(ent) && _proto.TryIndex(args.EnchantId, out var enchant))
        {
            SendPreparationMessage(args.User,
                Loc.GetString("clockwork-magic-prepared", ("item", ent.Owner), ("enchant", Loc.GetString(enchant.Name))));
        }
    }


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
        if (!_cultistQuery.HasComponent(user))
            return false;

        // Идентификаторы принадлежат серверному сеансу; клиент получает готовые записи через BUI.
        if (!_net.IsServer)
            return true;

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
        var choices = new Dictionary<string, EnchantMenuChoice>();

        foreach (var item in items)
        {
            entries.Add(new RadialSelectorEntry(
                Id: AddMenuChoice(choices, new SelectItemChoice(item.Entity)),
                Text: item.Name,
                PrototypeId: item.PrototypeId,
                KeepOpenOnSelect: true));
        }

        if (canMidas)
        {
            entries.Add(new RadialSelectorEntry(
                Id: AddMenuChoice(choices, new PrepareMidasChoice()),
                Text: Loc.GetString("clockwork-magic-midas-touch"),
                Icon: _cultistQuery.Comp(user).MidasPreparationIcon));
        }

        SetEnchantMenu(uiSource, user, null, entries, choices);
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
        if (!_net.IsServer)
            return;

        EnchantableItemComponent? comp = item.Comp;
        if (!_enchantableQuery.Resolve(item.Owner, ref comp, false)
            || !_cultistQuery.HasComponent(user)
            || !IsItemAccessibleForEnchant(item.Owner, user))
            return;

        var entries = GetAvailableEnchantEntriesForItem((item.Owner, comp), user, out var choices);

        SetEnchantMenu(uiSource, user, item.Owner, entries, choices);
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

        if (user != null && TryComp<ClockworkRevealedComponent>(user.Value, out var revealed))
            cost = (int)(cost * revealed.EnchantCostMultiplier);

        return Math.Max(1, cost);
    }

    /// <summary>
    /// Возвращает задержку каста с настроенным множителем ближайших закреплённых структур культа.
    /// </summary>
    public TimeSpan GetCastDelay(TimeSpan baseDelay, EntityUid user)
    {
        var modifier = float.PositiveInfinity;
        var userCoords = _transform.GetMapCoordinates(user);
        var structures = _lookup.GetEntitiesInRange<ClockworkStructureComponent>(
            userCoords, MathF.BitIncrement(_maxStructureBonusRadius), LookupFlags.All | LookupFlags.Approximate);
        foreach (var (uid, structure) in structures)
        {
            if (!_xformQuery.TryComp(uid, out var xform) || !xform.Anchored || _disguise.IsDisguised(uid) ||
                !float.IsFinite(structure.BonusRadius) || structure.BonusRadius < 0f ||
                !float.IsFinite(structure.CastTimeModifier) || structure.CastTimeModifier < 0f ||
                !_transform.GetMapCoordinates(uid, xform).InRange(userCoords, structure.BonusRadius))
            {
                continue;
            }

            // Перекрывающиеся ауры не перемножаются: действует наибольшее ускорение.
            modifier = Math.Min(modifier, structure.CastTimeModifier);
        }

        return TimeSpan.FromSeconds(baseDelay.TotalSeconds * (float.IsFinite(modifier) ? modifier : 1f));
    }

    /// <summary>
    /// Запускает DoAfter для наложения чар <paramref name="enchantId"/> на предмет <paramref name="item"/>.
    /// </summary>
    public void StartEnchantingItem(
        EntityUid user,
        Entity<EnchantableItemComponent> item,
        ProtoId<ItemEnchantPrototype> enchantId)
    {
        if (!_cultistQuery.HasComponent(user) || !CanEnchant(item, enchantId, user))
            return;

        if (!_proto.TryIndex(enchantId, out var enchantProto))
            return;

        var delay = GetCastDelay(enchantProto.CastDelay, user);

        var ev = new ClockworkEnchantDoAfterEvent(enchantId.Id);
        var doAfterArgs = new DoAfterArgs(EntityManager, user, delay, ev, item.Owner, target: item.Owner)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            NeedHand = false,
        };

        StartPreparation(doAfterArgs, GetEnchantPreparationMessage(item.Owner));
    }

    private string GetEnchantPreparationMessage(EntityUid item)
        => _heartQuery.HasComponent(item)
            ? Loc.GetString("clockwork-magic-heart-channeling")
            : Loc.GetString("clockwork-magic-start-cast", ("item", item));

    private void StartPreparation(DoAfterArgs args, string message)
    {
        if (_cultistQuery.TryComp(args.User, out var cultist))
            args.ObserverAnimation = cultist.PreparationObserverAnimation;
        if (_doAfter.TryStartDoAfter(args, out var id) && _doAfter.IsRunning(id))
            SendPreparationMessage(args.User, message);
    }

    private void SendInstantPreparationStart(DoAfterEvent args, string message)
    {
        // Мгновенный DoAfter вызывает обработчик до возврата из TryStartDoAfter.
        if (!args.DoAfter.Completed)
            SendPreparationMessage(args.User, message);
    }

    private void SendPreparationMessage(EntityUid user, string message)
    {
        if (_net.IsServer)
            RaiseLocalEvent(new ClockworkPreparationMessageEvent(user, message));
    }

    private List<(EntityUid Entity, string Name, string? PrototypeId)> GetEnchantableItems(EntityUid user)
    {
        var list = new List<(EntityUid Entity, string Name, string? PrototypeId)>();
        var seen = new HashSet<EntityUid>();

        foreach (var entity in _inventory.GetHandOrInventoryEntities(user))
        {
            if (_enchantableQuery.HasComponent(entity) && seen.Add(entity))
                list.Add(CreateItemEntry(entity));
        }

        var userCoords = _transform.GetMapCoordinates(user);
        foreach (var ent in GetHeartsInEnchantRange(userCoords))
        {
            if (ent.Comp.CurseDial || ent.Comp.Overheated)
                continue;

            if (_enchantableQuery.HasComponent(ent.Owner) && seen.Add(ent.Owner))
                list.Add(CreateItemEntry(ent.Owner));
        }

        return list;
    }

    private (EntityUid Entity, string Name, string? PrototypeId) CreateItemEntry(EntityUid uid)
    {
        var meta = _metaQuery.GetComponent(uid);
        var protoId = meta.EntityPrototype?.ID;

        return (uid, meta.EntityName, protoId);
    }

    private List<RadialSelectorEntry> GetAvailableEnchantEntriesForItem(
        Entity<EnchantableItemComponent> item,
        EntityUid user,
        out Dictionary<string, EnchantMenuChoice> choices)
    {
        var list = new List<RadialSelectorEntry>();
        choices = new Dictionary<string, EnchantMenuChoice>();

        _activeEnchantQuery.TryGetComponent(item.Owner, out var activeEnchant);
        var isHeart = _heartQuery.HasComponent(item.Owner);

        var allowed = item.Comp.AllowedEnchants ?? new HashSet<ProtoId<ItemEnchantPrototype>>();
        if (item.Comp.AllowedEnchants == null)
        {
            foreach (var prototype in _proto.EnumeratePrototypes<ItemEnchantPrototype>())
                allowed.Add(prototype.ID);
        }
        foreach (var enchantId in allowed)
        {
            if (isHeart && activeEnchant != null && enchantId == activeEnchant.EnchantId)
                continue;

            if (!CanEnchant(item, enchantId, user, quiet: true) || !_proto.TryIndex(enchantId, out var proto))
                continue;

            var cost = GetEnchantCost(enchantId, user);
            var label = cost > 0
                ? $"{Loc.GetString(proto.Name)} ({cost})"
                : Loc.GetString(proto.Name);

            list.Add(new RadialSelectorEntry(
                Id: AddMenuChoice(choices, new EnchantItemChoice(item.Owner, enchantId)),
                Text: label,
                Icon: proto.Icon));
        }

        return list;
    }

    private bool IsItemAccessibleForEnchant(EntityUid item, EntityUid user)
    {
        return _cultistQuery.HasComponent(user) &&
               (_enchant.IsItemAccessibleForEnchant(item, user) || IsHeartAccessibleForEnchant(item, user));
    }

    private bool IsHeartAccessibleForEnchant(EntityUid item, EntityUid user)
    {
        if (_heartQuery.TryGetComponent(item, out var heart)
            && !heart.CurseDial
            && !heart.Overheated
            && _xformQuery.TryGetComponent(user, out var userXform)
            && _xformQuery.TryGetComponent(item, out var itemXform)
            && IsInHeartEnchantRange(_transform.GetMapCoordinates(user, userXform),
                _transform.GetMapCoordinates(item, itemXform), heart.EnchantInteractionRange)
            && _interaction.InRangeUnobstructed(user, item, range: heart.EnchantInteractionRange))
        {
            return true;
        }

        return false;
    }

    /// <summary>
    /// Согласует радиус меню и применения чар: граница включена, карты должны совпадать.
    /// </summary>
    private static bool IsInHeartEnchantRange(MapCoordinates origin, MapCoordinates target, float range)
    {
        return range >= 0 && origin.MapId == target.MapId &&
               (target.Position - origin.Position).LengthSquared() <= range * range;
    }

    private IEnumerable<Entity<HeartOfRatvarComponent>> GetHeartsInEnchantRange(MapCoordinates center)
    {
        var hearts = _lookup.GetEntitiesInRange<HeartOfRatvarComponent>(
            center, MathF.BitIncrement(_maxHeartEnchantRange), LookupFlags.All | LookupFlags.Approximate);
        foreach (var (uid, heart) in hearts)
        {
            if (!_xformQuery.TryComp(uid, out var xform))
                continue;
            var coords = _transform.GetMapCoordinates(uid, xform);
            if (IsInHeartEnchantRange(center, coords, heart.EnchantInteractionRange))
                yield return (uid, heart);
        }
    }

    private bool IsHeartNear(EntityUid user)
    {
        var userCoords = _transform.GetMapCoordinates(user);
        foreach (var ent in GetHeartsInEnchantRange(userCoords))
        {
            if (!ent.Comp.CurseDial && !ent.Comp.Overheated && _enchantableQuery.HasComponent(ent.Owner))
                return true;
        }
        return false;
    }



    /// <summary>
    /// Передаёт применение чар общему механизму.
    /// </summary>
    public bool TryApplyEnchant(Entity<EnchantableItemComponent> item, ProtoId<ItemEnchantPrototype> id, EntityUid? user = null)
        => _enchant.TryApplyEnchant(item, id, user);

    public bool CanEnchant(Entity<EnchantableItemComponent> item, ProtoId<ItemEnchantPrototype> id, EntityUid? user = null, bool quiet = false)
        => _enchant.CanEnchant(item, id, user, quiet);

    public bool DeductCharge(Entity<ActiveItemEnchantComponent> item, int count = 1, EntityUid? user = null)
        => _enchant.DeductCharge(item, count, user);

    public bool TryDisenchant(Entity<ActiveItemEnchantComponent> item, EntityUid? user = null)
        => _enchant.TryDisenchant(item, user);

    private void OnEnchantAccess(ref ItemEnchantAccessEvent args)
    {
        if (args.Item.Comp.Faction != ClockworkCultistComponent.DefaultWorkshopFaction)
            return;
        if (args.User is { } user)
        {
            if (!_cultistQuery.HasComponent(user))
                args.Cancelled = true;
            args.Accessible |= IsHeartAccessibleForEnchant(args.Item.Owner, user);
        }
    }

    private void OnEnchantCost(ref ItemEnchantCostEvent args)
    {
        if (args.Faction == ClockworkCultistComponent.DefaultWorkshopFaction)
            args.Cost = CalculateCost(args.Cost, args.User);
    }

}
