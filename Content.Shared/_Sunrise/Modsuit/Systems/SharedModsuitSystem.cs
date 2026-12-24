using System.Diagnostics.CodeAnalysis;
using Content.Shared._Sunrise.Modsuit.Components;
using Content.Shared.ActionBlocker;
using Content.Shared.Actions;
using Content.Shared.Clothing.EntitySystems;
using Content.Shared.Containers;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Examine;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Humanoid;
using Content.Shared.IdentityManagement;
using Content.Shared.Inventory;
using Content.Shared.Inventory.Events;
using Content.Shared.Item;
using Content.Shared.Movement.Systems;
using Content.Shared.Popups;
using Content.Shared.Power.EntitySystems;
using Content.Shared.PowerCell;
using Content.Shared.Storage.EntitySystems;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Containers;
using Robust.Shared.Network;
using Robust.Shared.Timing;

namespace Content.Shared._Sunrise.Modsuit.Systems;

/// <summary>
/// Раскладывает модульный костюм на владельца, ведёт его питание и управляет установленными модулями.
/// </summary>
public abstract partial class SharedModsuitSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private INetManager _net = default!;
    [Dependency] private ActionBlockerSystem _actionBlocker = default!;
    [Dependency] private ActionContainerSystem _actionContainer = default!;
    [Dependency] private ClothingSystem _clothing = default!;
    [Dependency] private IdentitySystem _identity = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private ItemSlotsSystem _itemSlots = default!;
    [Dependency] private MetaDataSystem _metaData = default!;
    [Dependency] private MovementSpeedModifierSystem _movementSpeed = default!;
    [Dependency] private PowerCellSystem _powerCell = default!;
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedBatterySystem _battery = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedHideableHumanoidLayersSystem _hideableLayers = default!;
    [Dependency] private SharedItemSystem _item = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedUserInterfaceSystem _userInterface = default!;
    [Dependency] private ToggleableClothingSystem _toggleableClothing = default!;

    [Dependency] private EntityQuery<ModsuitComponent> _modsuitQuery;
    [Dependency] private EntityQuery<ModsuitCoreComponent> _coreQuery;
    [Dependency] private EntityQuery<ModsuitModuleComponent> _moduleQuery;
    [Dependency] private EntityQuery<ModsuitPartComponent> _partQuery;

    public override void Initialize()
    {
        base.Initialize();

        InitializeParts();
        InitializePower();
        InitializeModules();
        InitializeInterface();
        InitializeRelay();

        SubscribeLocalEvent<ModsuitComponent, ComponentInit>(OnInit);
        // Модули хранилища должны встать на место раньше, чем блок заполнят вещами.
        SubscribeLocalEvent<ModsuitComponent, MapInitEvent>(OnMapInit,
            before: [typeof(SharedStorageSystem), typeof(ContainerFillSystem)]);
        SubscribeLocalEvent<ModsuitComponent, GetItemActionsEvent>(OnGetItemActions);
        SubscribeLocalEvent<ModsuitComponent, GotEquippedEvent>(OnEquipped);
        SubscribeLocalEvent<ModsuitComponent, GotUnequippedEvent>(OnUnequipped);
        SubscribeLocalEvent<ModsuitComponent, BeingUnequippedAttemptEvent>(OnUnequipAttempt);
        SubscribeLocalEvent<ModsuitComponent, EntInsertedIntoContainerMessage>(OnEntInserted);
        SubscribeLocalEvent<ModsuitComponent, EntRemovedFromContainerMessage>(OnEntRemoved);
        SubscribeLocalEvent<ModsuitComponent, InventoryRelayedEvent<RefreshMovementSpeedModifiersEvent>>(OnRefreshSpeed);
        SubscribeLocalEvent<ModsuitComponent, ExaminedEvent>(OnExamined);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        UpdateSealing();
    }

    private void OnInit(Entity<ModsuitComponent> ent, ref ComponentInit args)
    {
        ent.Comp.PartContainer = _container.EnsureContainer<Container>(ent.Owner, ModsuitComponent.PartContainerId);
        ent.Comp.ModuleContainer = _container.EnsureContainer<Container>(ent.Owner, ModsuitComponent.ModuleContainerId);
    }

    private void OnMapInit(Entity<ModsuitComponent> ent, ref MapInitEvent args)
    {
        // Блок, сохранённый на карте сразу надетым, события надевания не получает.
        if (_inventory.InSlotWithAnyFlags(ent.Owner, ent.Comp.WornSlots))
            ent.Comp.Wearer = Transform(ent).ParentUid;

        SpawnParts(ent);

        foreach (var module in ent.Comp.StartingModules)
        {
            if (!TrySpawnInContainer(module, ent.Owner, ModsuitComponent.ModuleContainerId, out _))
                Log.Error($"Failed to install starting module {module} into {ToPrettyString(ent)}");
        }

        _actionContainer.EnsureAction(ent.Owner, ref ent.Comp.DeployActionEntity, ent.Comp.DeployAction);
        _actionContainer.EnsureAction(ent.Owner, ref ent.Comp.ActivateActionEntity, ent.Comp.ActivateAction);
        _actionContainer.EnsureAction(ent.Owner, ref ent.Comp.PanelActionEntity, ent.Comp.PanelAction);
        _actionContainer.EnsureAction(ent.Owner, ref ent.Comp.QuickMenuActionEntity, ent.Comp.QuickMenuAction);
        Dirty(ent);
    }

    private void OnGetItemActions(Entity<ModsuitComponent> ent, ref GetItemActionsEvent args)
    {
        if (args.SlotFlags is not { } slot || (slot & ent.Comp.WornSlots) == 0)
            return;

        args.AddAction(ref ent.Comp.DeployActionEntity, ent.Comp.DeployAction);
        args.AddAction(ref ent.Comp.ActivateActionEntity, ent.Comp.ActivateAction);
        args.AddAction(ref ent.Comp.PanelActionEntity, ent.Comp.PanelAction);
        args.AddAction(ref ent.Comp.QuickMenuActionEntity, ent.Comp.QuickMenuAction);
    }

    private void OnEquipped(Entity<ModsuitComponent> ent, ref GotEquippedEvent args)
    {
        if (_timing.ApplyingState || (args.SlotFlags & ent.Comp.WornSlots) == 0)
            return;

        ent.Comp.Wearer = args.EquipTarget;
        Dirty(ent);

        var ev = new ModsuitWornEvent(args.EquipTarget);
        RaiseOnModules(ent, ref ev);

        RefreshModuleActions(ent);
        UpdateUi(ent);
    }

    private void OnUnequipped(Entity<ModsuitComponent> ent, ref GotUnequippedEvent args)
    {
        if (_timing.ApplyingState || ent.Comp.Wearer == null)
            return;

        ResetSuit(ent);

        ent.Comp.Wearer = null;
        Dirty(ent);

        RefreshModuleActions(ent);
        UpdateUi(ent);
    }

    private void OnUnequipAttempt(Entity<ModsuitComponent> ent, ref BeingUnequippedAttemptEvent args)
    {
        if (args.User != args.UnEquipTarget || !HasDeployedParts(ent))
            return;

        args.Cancel();
        args.Reason = "modsuit-popup-unequip-deployed";
    }

    private void OnEntInserted(Entity<ModsuitComponent> ent, ref EntInsertedIntoContainerMessage args)
    {
        if (!_timing.ApplyingState)
        {
            if (args.Container.ID == ModsuitComponent.ModuleContainerId)
                OnModuleInserted(ent, args.Entity);
            else if (args.Container.ID == ent.Comp.CoreSlotId)
                RefreshDraw(ent);
        }

        UpdateUi(ent);
    }

    private void OnEntRemoved(Entity<ModsuitComponent> ent, ref EntRemovedFromContainerMessage args)
    {
        if (!_timing.ApplyingState)
        {
            if (args.Container.ID == ModsuitComponent.ModuleContainerId)
                OnModuleRemoved(ent, args.Entity);
            else if (args.Container.ID == ent.Comp.CoreSlotId)
                OnCoreRemoved(ent, args.Entity);
        }

        UpdateUi(ent);
    }

    private void OnRefreshSpeed(Entity<ModsuitComponent> ent, ref InventoryRelayedEvent<RefreshMovementSpeedModifiersEvent> args)
    {
        if (ent.Comp.State != ModsuitState.Active && HasDeployedParts(ent))
            args.Args.ModifySpeed(ent.Comp.UnpoweredSpeedModifier);

        RelayInventoryEvent(ent, ref args);
    }

    private void OnExamined(Entity<ModsuitComponent> ent, ref ExaminedEvent args)
    {
        if (!args.IsInDetailsRange)
            return;

        using (args.PushGroup(nameof(ModsuitComponent)))
        {
            args.PushMarkup(Loc.GetString("modsuit-examine-complexity",
                ("used", GetUsedComplexity(ent)),
                ("max", ent.Comp.MaxComplexity)));

            if (!TryGetCore(ent, out _))
                args.PushMarkup(Loc.GetString("modsuit-examine-no-core"));
        }
    }

    /// <summary>
    /// Может ли <paramref name="user"/> управлять костюмом. Надетым костюмом управляет только владелец.
    /// </summary>
    public bool CanOperate(Entity<ModsuitComponent> ent, EntityUid user, bool quiet = false, bool allowIncapacitated = false)
    {
        if (ent.Comp.Wearer != null && ent.Comp.Wearer != user)
            return false;

        if (!allowIncapacitated && !_actionBlocker.CanInteract(user, ent.Comp.Wearer == null ? ent.Owner : null))
            return false;

        var ev = new ModsuitOperateAttemptEvent(user);
        RaiseOnModules(ent, ref ev);
        if (!ev.Cancelled)
            return true;

        if (!quiet && ev.Reason != null)
            _popup.PopupEntity(Loc.GetString(ev.Reason), ent, user);

        return false;
    }

    /// <summary>
    /// Мгновенно выключает костюм и складывает все детали, минуя поочерёдную разгерметизацию.
    /// </summary>
    private void ResetSuit(Entity<ModsuitComponent> ent)
    {
        DisableModules(ent);
        RemComp<ActiveModsuitSealComponent>(ent);
        SetState(ent, ModsuitState.Inactive);

        foreach (var part in GetParts(ent))
        {
            SetPartSealed(part, false);
            RetractPart(ent, part);
        }
    }

    /// <summary>
    /// Меняет состояние костюма вместе со всем, что от него зависит.
    /// </summary>
    private void SetState(Entity<ModsuitComponent> ent, ModsuitState state)
    {
        if (ent.Comp.State == state)
            return;

        ent.Comp.State = state;
        Dirty(ent);

        var active = state == ModsuitState.Active;
        _clothing.SetEquippedPrefix(ent, active ? ent.Comp.SealedPrefix : null);
        _appearance.SetData(ent, ModsuitVisuals.Sealed, active);
        _actions.SetToggled(ent.Comp.ActivateActionEntity, state is ModsuitState.Active or ModsuitState.Sealing);
        RefreshCoreLock(ent);

        if (ent.Comp.Wearer is { } wearer)
            _movementSpeed.RefreshMovementSpeedModifiers(wearer);

        RefreshDraw(ent);
        UpdateUi(ent);
    }

    /// <summary>
    /// Проигрывает звук события, которое случилось само. Его предсказывают все, кто видит костюм, поэтому звук шлёт только сервер.
    /// </summary>
    private void PlayTimedSound(SoundSpecifier? sound, EntityUid uid)
    {
        if (_net.IsServer)
            _audio.PlayPvs(sound, uid);
    }

    /// <summary>
    /// Поднимает событие на всех установленных модулях.
    /// </summary>
    private void RaiseOnModules<TEvent>(Entity<ModsuitComponent> ent, ref TEvent args) where TEvent : notnull
    {
        foreach (var module in GetModules(ent))
        {
            RaiseLocalEvent(module, ref args);
        }
    }

    /// <summary>
    /// Передаёт модулям событие, поднятое на костюме или его ядре.
    /// </summary>
    private void RelayToModules<TEvent>(Entity<ModsuitComponent> ent, ref TEvent args) where TEvent : notnull
    {
        var ev = new ModsuitModuleRelayedEvent<TEvent>(ent, args);
        RaiseOnModules(ent, ref ev);
        args = ev.Args;
    }

    /// <summary>
    /// Обновляет открытые интерфейсы костюма.
    /// </summary>
    protected virtual void UpdateUi(Entity<ModsuitComponent> ent)
    {
    }
}
