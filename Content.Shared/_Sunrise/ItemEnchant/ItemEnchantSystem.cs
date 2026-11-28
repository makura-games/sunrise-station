using Content.Shared._Sunrise.FactionWorkshop;
using Content.Shared.Clothing.Components;
using Content.Shared.Clothing.EntitySystems;
using Content.Shared.DoAfter;
using Content.Shared.Examine;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Inventory;
using Content.Shared.Item;
using Content.Shared.Popups;
using Content.Shared.Verbs;
using Content.Shared.Whitelist;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.Manager;
using Robust.Shared.Utility;

namespace Content.Shared._Sunrise.ItemEnchant;

/// <summary>
/// Применяет и снимает чары, управляет зарядами и запрашивает внешнюю политику доступа и стоимости.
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
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedItemSystem _item = default!;
    [Dependency] private ClothingSystem _clothing = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private EntityQuery<EnchantableItemComponent> _enchantableQuery = default!;
    [Dependency] private EntityQuery<ActiveItemEnchantComponent> _activeEnchantQuery = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<ItemEnchanterComponent, InteractUsingEvent>(OnInteractUsing);
        SubscribeLocalEvent<ItemEnchanterComponent, ItemEnchantDoAfterEvent>(OnDoAfter);
        SubscribeLocalEvent<ActiveItemEnchantComponent, ExaminedEvent>(OnActiveEnchantExamined);
        SubscribeLocalEvent<ActiveItemEnchantComponent, GetVerbsEvent<ActivationVerb>>(OnActiveEnchantGetVerbs);
    }

    private void OnActiveEnchantExamined(Entity<ActiveItemEnchantComponent> ent, ref ExaminedEvent args)
    {
        var enchantName = ent.Comp.EnchantId.Id;
        if (_proto.TryIndex<ItemEnchantPrototype>(ent.Comp.EnchantId, out var enchantProto))
            enchantName = Loc.TryGetString(enchantProto.Name, out var locName) ? locName : enchantProto.Name;

        args.PushMarkup(Loc.GetString("item-enchant-examined",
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
            Text = Loc.GetString("item-enchant-disenchant-verb"),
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

        args.Handled = TryStartEnchanting(enchanter.AsNullable(), args.Used, args.User);
    }

    private void OnDoAfter(Entity<ItemEnchanterComponent> enchanter, ref ItemEnchantDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled || args.Target == null)
            return;

        if (!_enchantableQuery.TryGetComponent(args.Target.Value, out var enchantable))
            return;

        if (CanStartEnchanting(enchanter, (args.Target.Value, enchantable), args.User)
            && TryApplyEnchant((args.Target.Value, enchantable), enchanter.Comp.Enchant, args.User))
        {
            if (enchanter.Comp.ConsumeOnUse && _net.IsServer)
                QueueDel(enchanter.Owner);
        }

        args.Handled = true;
    }

    /// <summary>
    /// Возвращает стоимость чар с учётом политики выбранной фракции.
    /// </summary>
    public int GetEnchantCost(ProtoId<ItemEnchantPrototype> enchantId, EntityUid? user = null, ProtoId<SunriseFactionPrototype>? faction = null)
    {
        if (!_proto.TryIndex(enchantId, out var proto))
            return 0;
        var ev = new ItemEnchantCostEvent(faction, user, proto.PowerCost);
        RaiseLocalEvent(ref ev);
        return Math.Max(0, ev.Cost);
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

        if (!_proto.TryIndex(enchantId, out var prototype) || prototype.Charges <= 0)
            return false;

        if (TerminatingOrDeleted(item.Owner) || EntityManager.IsQueuedForDeletion(item.Owner))
            return false;

        var access = new ItemEnchantAccessEvent((item.Owner, comp), user, quiet,
            user == null || IsItemAccessibleForEnchant(item.Owner, user.Value));
        RaiseLocalEvent(ref access);
        if (access.Cancelled)
            return false;

        if (!access.Accessible)
        {
            if (!quiet && _net.IsServer && user != null)
                _popup.PopupEntity(Loc.GetString("item-enchant-must-hold"), item.Owner, user.Value);
            return false;
        }

        if (comp.AllowedEnchants != null && !comp.AllowedEnchants.Contains(enchantId))
        {
            if (!quiet && user != null && _net.IsServer)
                _popup.PopupEntity(Loc.GetString("item-enchant-not-allowed"), item.Owner, user.Value);
            return false;
        }

        var cost = GetEnchantCost(enchantId, user, comp.Faction);
        if (cost > 0 && comp.Faction is { } faction)
        {
            var powerEv = new GetFactionWorkshopPowerEvent(faction);
            RaiseLocalEvent(ref powerEv);
            if (!powerEv.UsesPower || powerEv.AvailablePower < cost)
            {
                if (!quiet && user != null && _net.IsServer)
                {
                    _popup.PopupEntity(
                        Loc.GetString("item-enchant-not-enough-power", ("needed", cost), ("available", powerEv.AvailablePower)),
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

        var cost = GetEnchantCost(enchantId, user, comp.Faction);
        if (cost > 0 && comp.Faction is { } faction)
        {
            var powerEv = new GetFactionWorkshopPowerEvent(faction);
            RaiseLocalEvent(ref powerEv);
            if (!powerEv.UsesPower)
                return false;
            {
                var consumeEv = new TryConsumeFactionWorkshopPowerEvent(faction, cost);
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

        if (enchantProto.OverlayRsi is { } overlayRsi && !string.IsNullOrEmpty(enchantProto.OverlayState))
        {
            EnsureComp<AppearanceComponent>(item.Owner);
            _appearance.SetData(item.Owner, ItemEnchantVisuals.OverlayRsi, overlayRsi);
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
        {
            _appearance.SetData(item.Owner, ItemEnchantVisuals.OverlayState, string.Empty, appearance);
            _appearance.RemoveData(item.Owner, ItemEnchantVisuals.OverlayRsi, appearance);
        }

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
        => DeductCharge(item, out _, count, user);

    /// <summary>
    /// Возвращает успех списания; исчерпание зарядов сообщается отдельно через <paramref name="exhausted"/>.
    /// </summary>
    public bool DeductCharge(Entity<ActiveItemEnchantComponent> item, out bool exhausted, int count = 1, EntityUid? user = null)
    {
        exhausted = false;
        if (!_net.IsServer || count <= 0)
            return false;

        ActiveItemEnchantComponent? comp = item.Comp;
        if (!_activeEnchantQuery.Resolve(item.Owner, ref comp, false))
            return false;

        if (comp.RemainingCharges < count || TerminatingOrDeleted(item.Owner) || EntityManager.IsQueuedForDeletion(item.Owner))
            return false;

        comp.RemainingCharges -= count;
        Dirty(item.Owner, comp);

        if (comp.RemainingCharges <= 0)
        {
            exhausted = true;
            TryDisenchant((item.Owner, comp), user);
        }

        return true;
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
        if (TerminatingOrDeleted(enchanter.Owner) || EntityManager.IsQueuedForDeletion(enchanter.Owner))
            return false;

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
    public bool TryStartEnchanting(
        Entity<ItemEnchanterComponent?> enchanter,
        EntityUid item,
        EntityUid user)
    {
        if (!Resolve(enchanter, ref enchanter.Comp, false)
            || !_enchantableQuery.TryGetComponent(item, out var enchantable)
            || !CanStartEnchanting((enchanter.Owner, enchanter.Comp), (item, enchantable), user))
            return false;

        return TryStartEnchanting((enchanter.Owner, enchanter.Comp), (item, enchantable), user);
    }

    public bool TryStartEnchanting(
        Entity<ItemEnchanterComponent> enchanter,
        Entity<EnchantableItemComponent> item,
        EntityUid user)
    {
        if (!CanStartEnchanting(enchanter, item, user))
            return false;

        var doAfterArgs = new DoAfterArgs(EntityManager, user, enchanter.Comp.DoAfterDelay, new ItemEnchantDoAfterEvent(), enchanter.Owner, target: item.Owner, used: enchanter.Owner)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            NeedHand = true,
        };

        return _doAfter.TryStartDoAfter(doAfterArgs);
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
        return false;
    }
}
