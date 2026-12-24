using System.Diagnostics.CodeAnalysis;
using Content.Shared._Sunrise.Modsuit.Components;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Interaction;
using Content.Shared.Storage.EntitySystems;

namespace Content.Shared._Sunrise.Modsuit.Systems;

/// <summary>
/// Управление костюмом из интерфейса и предметами в руке.
/// </summary>
public abstract partial class SharedModsuitSystem
{
    private void InitializeInterface()
    {
        // Модули, батарейки и топливо попадают в костюм раньше, чем хранилище успеет убрать их внутрь.
        SubscribeLocalEvent<ModsuitComponent, InteractUsingEvent>(OnInteractUsing,
            before: [typeof(SharedStorageSystem), typeof(ItemSlotsSystem)]);
        SubscribeLocalEvent<ModsuitComponent, ModsuitToggleQuickMenuEvent>(OnQuickMenuAction);

        Subs.BuiEvents<ModsuitComponent>(ModsuitUiKey.Panel, subs =>
        {
            subs.Event<ModsuitToggleDeployMessage>(OnToggleDeployMessage);
            subs.Event<ModsuitToggleActiveMessage>(OnToggleActiveMessage);
            subs.Event<ModsuitTogglePartMessage>(OnTogglePartMessage);
            subs.Event<ModsuitPowerSlotMessage>(OnPowerSlotMessage);
            subs.Event<ModsuitInstallModuleMessage>(OnInstallModuleMessage);
            subs.Event<ModsuitEjectModuleMessage>(OnEjectModuleMessage);
            subs.Event<ModsuitPinModuleMessage>(OnPinModuleMessage);
        });

        // Приходит и из окна, и из радиального меню, поэтому подписка без ключа интерфейса.
        SubscribeLocalEvent<ModsuitComponent, ModsuitActivateModuleMessage>(OnActivateModuleMessage);
    }

    private void OnInteractUsing(Entity<ModsuitComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled)
            return;

        if (_moduleQuery.TryComp(args.Used, out var module))
        {
            TryInstallModule(ent, (args.Used, module), args.User);
            args.Handled = true;
            return;
        }

        // Подходит ли предмет как батарейка или топливо, решает само ядро.
        if (TryGetCore(ent, out var core) && CanChangeModules(ent, args.User, quiet: true))
            RaiseLocalEvent(core.Value, args);
    }

    private void OnQuickMenuAction(Entity<ModsuitComponent> ent, ref ModsuitToggleQuickMenuEvent args)
    {
        if (!args.Handled)
            args.Handled = TryToggleQuickMenu(ent, args.Performer);
    }

    private void OnToggleDeployMessage(Entity<ModsuitComponent> ent, ref ModsuitToggleDeployMessage args)
    {
        TryToggleDeploy(ent, args.Actor);
    }

    private void OnToggleActiveMessage(Entity<ModsuitComponent> ent, ref ModsuitToggleActiveMessage args)
    {
        TryToggleActive(ent, args.Actor);
    }

    private void OnTogglePartMessage(Entity<ModsuitComponent> ent, ref ModsuitTogglePartMessage args)
    {
        TryTogglePart(ent, args.Slot, args.Actor);
    }

    private void OnPowerSlotMessage(Entity<ModsuitComponent> ent, ref ModsuitPowerSlotMessage args)
    {
        if (TryUsePowerSlot(ent, args.Slot, args.Actor))
            UpdateUi(ent);
    }

    private void OnInstallModuleMessage(Entity<ModsuitComponent> ent, ref ModsuitInstallModuleMessage args)
    {
        if (_hands.TryGetActiveItem(args.Actor, out var held) && _moduleQuery.TryComp(held, out var module))
            TryInstallModule(ent, (held.Value, module), args.Actor);
    }

    private void OnEjectModuleMessage(Entity<ModsuitComponent> ent, ref ModsuitEjectModuleMessage args)
    {
        if (TryGetInstalledModule(ent, args.Module, out var module))
            TryEjectModule(ent, module.Value, args.Actor);
    }

    private void OnActivateModuleMessage(Entity<ModsuitComponent> ent, ref ModsuitActivateModuleMessage args)
    {
        if (TryGetInstalledModule(ent, args.Module, out var module))
            TryUseModule(ent, module.Value, args.Actor);
    }

    private void OnPinModuleMessage(Entity<ModsuitComponent> ent, ref ModsuitPinModuleMessage args)
    {
        if (TryGetInstalledModule(ent, args.Module, out var module))
            TryTogglePin(ent, module.Value, args.Actor);
    }

    /// <summary>
    /// Открывает или закрывает круговое меню, если в нём есть что показать.
    /// </summary>
    public bool TryToggleQuickMenu(Entity<ModsuitComponent> ent, EntityUid user)
    {
        if (HasUsableModules(ent))
            return _userInterface.TryToggleUi(ent.Owner, ModsuitUiKey.QuickMenu, user);

        _popup.PopupEntity(Loc.GetString("modsuit-popup-no-usable-modules"), ent, user);
        return false;
    }

    private bool HasUsableModules(Entity<ModsuitComponent> ent)
    {
        foreach (var module in GetModules(ent))
        {
            if (module.Comp.ModuleType != ModsuitModuleType.Passive)
                return true;
        }

        return false;
    }

    private bool TryGetInstalledModule(
        Entity<ModsuitComponent> ent,
        NetEntity netModule,
        [NotNullWhen(true)] out Entity<ModsuitModuleComponent>? module)
    {
        module = null;

        if (!TryGetEntity(netModule, out var uid) || !_moduleQuery.TryComp(uid, out var comp) || comp.Modsuit != ent.Owner)
            return false;

        module = (uid.Value, comp);
        return true;
    }
}
