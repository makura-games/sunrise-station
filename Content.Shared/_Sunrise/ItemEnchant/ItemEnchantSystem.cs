using Content.Shared._Sunrise.FactionWorkshop;
using Content.Shared._Sunrise.EntityEffects;
using Content.Shared.Clothing.Components;
using Content.Shared.Clothing.EntitySystems;
using Content.Shared.Examine;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Inventory;
using Content.Shared.Item;
using Content.Shared.Popups;
using Content.Shared.Verbs;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Network;
using Robust.Shared.Localization;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.Manager;
using Robust.Shared.Utility;

namespace Content.Shared._Sunrise.ItemEnchant;

/// <summary>
/// Применяет и снимает чары, управляет зарядами и запрашивает внешнюю политику доступа и стоимости.
/// </summary>
public sealed partial class ItemEnchantSystem : EntitySystem
{
    [Dependency] private ILocalizationManager _loc = default!;
    [Dependency] private IComponentFactory _factory = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private ISerializationManager _seriMan = default!;
    [Dependency] private INetManager _net = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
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
        SubscribeLocalEvent<ActiveItemEnchantComponent, MeleeEffectsAppliedEvent>(OnMeleeEffectsApplied);
        SubscribeLocalEvent<ActiveItemEnchantComponent, ExaminedEvent>(OnActiveEnchantExamined);
        SubscribeLocalEvent<ActiveItemEnchantComponent, GetVerbsEvent<ActivationVerb>>(OnActiveEnchantGetVerbs);
    }

    private void OnMeleeEffectsApplied(Entity<ActiveItemEnchantComponent> ent, ref MeleeEffectsAppliedEvent args)
    {
        if (_net.IsServer && _proto.TryIndex(ent.Comp.EnchantId, out var prototype) && prototype.ConsumeOnMeleeEffect)
            DeductCharge(ent, user: args.User);
    }

    private void OnActiveEnchantExamined(Entity<ActiveItemEnchantComponent> ent, ref ExaminedEvent args)
    {
        var enchantName = ent.Comp.EnchantId.Id;
        if (_proto.TryIndex<ItemEnchantPrototype>(ent.Comp.EnchantId, out var enchantProto))
            enchantName = _loc.TryGetString(enchantProto.Name, out var locName) ? locName : enchantProto.Name;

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
        foreach (var data in prototype.Components.Values)
        {
            if (data.Component is ActiveItemEnchantComponent or EnchantableItemComponent or TransformComponent or MetaDataComponent)
                return false;
        }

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
        EntityUid? user = null,
        bool showSuccessPopup = true)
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

        var prepared = new Dictionary<string, Component>();
        var previous = new Dictionary<string, Component>();
        _activeEnchantQuery.TryGetComponent(item.Owner, out var oldActive);
        var oldHeld = CompOrNull<ItemComponent>(item.Owner)?.HeldPrefix;
        var oldEquipped = CompOrNull<ClothingComponent>(item.Owner)?.EquippedPrefix;
        var oldEnchant = comp.AppliedEnchant;
        var hadAppearance = TryComp<AppearanceComponent>(item.Owner, out var oldAppearance);
        ResPath oldRsi = default;
        string? oldState = null;
        var hadRsi = hadAppearance && _appearance.TryGetData(item.Owner, ItemEnchantVisuals.OverlayRsi, out oldRsi, oldAppearance);
        var hadState = hadAppearance && _appearance.TryGetData(item.Owner, ItemEnchantVisuals.OverlayState, out oldState, oldAppearance);

        Component CopyComponent(string name, IComponent source)
        {
            var copy = (object) _factory.GetComponent(name);
            _seriMan.CopyTo(source, ref copy);
            return (Component) copy!;
        }

        try
        {
            foreach (var (name, data) in enchantProto.Components)
            {
                if (!HasComp(item.Owner, data.Component.GetType()) || oldActive?.AddedComponents.Contains(name) == true)
                    prepared.Add(name, CopyComponent(name, data.Component));
            }
            if (oldActive != null)
            {
                foreach (var name in oldActive.AddedComponents)
                {
                    var type = _factory.GetRegistration(name).Type;
                    if (TryComp(item.Owner, type, out var existing))
                        previous.Add(name, CopyComponent(name, existing));
                }
            }
        }
        catch (Exception e)
        {
            Log.Error($"Failed to prepare enchant {enchantId} on {ToPrettyString(item.Owner)}: {e}");
            return false;
        }

        var paymentFaction = comp.Faction;
        var cost = GetEnchantCost(enchantId, user, paymentFaction);
        var paid = false;
        if (cost > 0 && paymentFaction is { } faction)
        {
            var consumeEv = new TryConsumeFactionWorkshopPowerEvent(faction, cost);
            RaiseLocalEvent(ref consumeEv);
            if (!consumeEv.Success)
                return false;
            paid = true;
        }

        var installed = new HashSet<string>();
        ActiveItemEnchantComponent activeComp;
        try
        {
            if (TerminatingOrDeleted(item.Owner) || EntityManager.IsQueuedForDeletion(item.Owner))
                throw new InvalidOperationException("Enchant target is being deleted");
            foreach (var name in previous.Keys)
                RemComp(item.Owner, _factory.GetRegistration(name).Type);
            foreach (var (name, added) in prepared)
            {
                installed.Add(name);
                AddComp(item.Owner, added);
                if (!TryComp(item.Owner, added.GetType(), out var actual) || actual != added ||
                    TerminatingOrDeleted(item.Owner) || EntityManager.IsQueuedForDeletion(item.Owner))
                    throw new InvalidOperationException("Enchant component did not survive initialization");
            }

            activeComp = EnsureComp<ActiveItemEnchantComponent>(item.Owner);
            activeComp.OriginalHeldPrefix = oldActive != null ? oldActive.OriginalHeldPrefix : oldHeld;
            activeComp.OriginalEquippedPrefix = oldActive != null ? oldActive.OriginalEquippedPrefix : oldEquipped;
            if (HasComp<ItemComponent>(item.Owner))
                _item.SetHeldPrefix(item.Owner, enchantProto.InhandPrefix ?? activeComp.OriginalHeldPrefix);
            if (HasComp<ClothingComponent>(item.Owner))
                _clothing.SetEquippedPrefix(item.Owner, enchantProto.InhandPrefix ?? activeComp.OriginalEquippedPrefix);

            EnsureComp<AppearanceComponent>(item.Owner);
            _appearance.SetData(item.Owner, ItemEnchantVisuals.OverlayState, enchantProto.OverlayState ?? string.Empty);
            if (enchantProto.OverlayRsi is { } overlayRsi)
                _appearance.SetData(item.Owner, ItemEnchantVisuals.OverlayRsi, overlayRsi);
            else
                _appearance.RemoveData(item.Owner, ItemEnchantVisuals.OverlayRsi);
        }
        catch (Exception e)
        {
            Log.Error($"Failed to apply enchant {enchantId} on {ToPrettyString(item.Owner)}: {e}");
            if (paid)
            {
                var refund = new RefundFactionWorkshopPowerEvent(paymentFaction, cost);
                RaiseLocalEvent(ref refund);
            }
            if (!TerminatingOrDeleted(item.Owner))
            {
                foreach (var name in installed)
                {
                    var type = _factory.GetRegistration(name).Type;
                    if (TryComp(item.Owner, type, out var current) && current == prepared[name])
                        RemComp(item.Owner, type);
                }
                foreach (var restored in previous.Values)
                    AddComp(item.Owner, restored, overwrite: true);
                if (oldActive == null)
                    RemComp<ActiveItemEnchantComponent>(item.Owner);
                if (HasComp<ItemComponent>(item.Owner))
                    _item.SetHeldPrefix(item.Owner, oldHeld);
                if (HasComp<ClothingComponent>(item.Owner))
                    _clothing.SetEquippedPrefix(item.Owner, oldEquipped);
                if (hadAppearance)
                {
                    if (hadState && oldState != null)
                        _appearance.SetData(item.Owner, ItemEnchantVisuals.OverlayState, oldState);
                    else
                        _appearance.RemoveData(item.Owner, ItemEnchantVisuals.OverlayState);
                    if (hadRsi)
                        _appearance.SetData(item.Owner, ItemEnchantVisuals.OverlayRsi, oldRsi);
                    else
                        _appearance.RemoveData(item.Owner, ItemEnchantVisuals.OverlayRsi);
                }
                else
                    RemComp<AppearanceComponent>(item.Owner);
                comp.AppliedEnchant = oldEnchant;
            }
            return false;
        }

        if (oldActive != null)
        {
            var removed = new ItemDisenchantedEvent(user ?? item.Owner);
            RaiseLocalEvent(item.Owner, ref removed);
        }
        activeComp.EnchantId = enchantId;
        activeComp.RemainingCharges = enchantProto.Charges;
        activeComp.MaxCharges = enchantProto.Charges;
        activeComp.AddedComponents = installed;
        comp.AppliedEnchant = enchantId;
        Dirty(item.Owner, comp);
        Dirty(item.Owner, activeComp);

        if (enchantProto.ApplySound != null)
            _audio.PlayPvs(enchantProto.ApplySound, item.Owner);

        var ev = new ItemEnchantedEvent(user ?? item.Owner, enchantId);
        RaiseLocalEvent(item.Owner, ref ev);

        if (showSuccessPopup && user != null)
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
        DirtyField(item.Owner, comp, nameof(ActiveItemEnchantComponent.RemainingCharges));

        if (comp.RemainingCharges <= 0)
        {
            exhausted = true;
            TryDisenchant((item.Owner, comp), user);
        }

        return true;
    }

    public bool IsItemAccessibleForEnchant(EntityUid item, EntityUid user)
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
