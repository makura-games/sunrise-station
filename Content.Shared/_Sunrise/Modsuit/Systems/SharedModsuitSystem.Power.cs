using System.Diagnostics.CodeAnalysis;
using Content.Shared._Sunrise.Modsuit.Components;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Emag.Systems;
using Content.Shared.Emp;
using Content.Shared.Popups;
using Content.Shared.Power;
using Content.Shared.Power.Components;
using Content.Shared.PowerCell;
using Content.Shared.PowerCell.Components;

namespace Content.Shared._Sunrise.Modsuit.Systems;

/// <summary>
/// Питание костюма от ядра и реакция на его потерю.
/// </summary>
public abstract partial class SharedModsuitSystem
{
    private void InitializePower()
    {
        SubscribeLocalEvent<ModsuitCoreComponent, RefreshChargeRateEvent>(OnCoreRefreshChargeRate);
        SubscribeLocalEvent<ModsuitCoreComponent, BatteryStateChangedEvent>(OnCoreBatteryStateChanged);
        SubscribeLocalEvent<ModsuitCoreComponent, PowerCellChangedEvent>(OnCoreCellChanged);
        SubscribeLocalEvent<ModsuitCoreComponent, EmpAttemptEvent>(OnCoreEmpAttempt);
        SubscribeLocalEvent<ModsuitComponent, EmpAttemptEvent>(OnEmpAttempt);
        SubscribeLocalEvent<ModsuitComponent, EmpPulseEvent>(OnEmpPulse);
        SubscribeLocalEvent<ModsuitComponent, GotEmaggedEvent>(OnEmagged);
    }

    private void OnCoreRefreshChargeRate(Entity<ModsuitCoreComponent> ent, ref RefreshChargeRateEvent args)
    {
        if (!ent.Comp.Infinite && TryGetPoweredSuit(ent, out var modsuit))
            args.NewChargeRate -= GetDraw(modsuit.Value);
    }

    private void OnCoreBatteryStateChanged(Entity<ModsuitCoreComponent> ent, ref BatteryStateChangedEvent args)
    {
        if (args.NewState == BatteryState.Empty && TryGetPoweredSuit(ent, out var modsuit))
            OnPowerLost(modsuit.Value);
    }

    private void OnCoreCellChanged(Entity<ModsuitCoreComponent> ent, ref PowerCellChangedEvent args)
    {
        if (!TryGetPoweredSuit(ent, out var modsuit))
            return;

        if (args.Ejected)
            OnPowerLost(modsuit.Value);

        UpdateUi(modsuit.Value);
    }

    private void OnCoreRemoved(Entity<ModsuitComponent> ent, EntityUid core)
    {
        // Ядро уже вне костюма, поэтому его батарею обновляем отдельно.
        if (_powerCell.TryGetBatteryFromSlotOrEntity(core, out var battery))
            _battery.RefreshChargeRate(battery.Value.AsNullable());

        OnPowerLost(ent);
    }

    private void OnCoreEmpAttempt(Entity<ModsuitCoreComponent> ent, ref EmpAttemptEvent args)
    {
        if (TryGetPoweredSuit(ent, out var modsuit))
            RelayToModules(modsuit.Value, ref args);
    }

    private void OnEmpAttempt(Entity<ModsuitComponent> ent, ref EmpAttemptEvent args)
    {
        RelayToModules(ent, ref args);
    }

    private void OnEmpPulse(Entity<ModsuitComponent> ent, ref EmpPulseEvent args)
    {
        args.Affected = true;

        foreach (var module in GetModules(ent))
        {
            if (module.Comp.ModuleType != ModsuitModuleType.Passive)
                SetModuleEnabled(ent, module, false);
        }
    }

    private void OnEmagged(Entity<ModsuitComponent> ent, ref GotEmaggedEvent args)
    {
        RelayToModules(ent, ref args);
    }

    private void OnPowerLost(Entity<ModsuitComponent> ent)
    {
        if (ent.Comp.State is not (ModsuitState.Active or ModsuitState.Sealing))
            return;

        StartDeactivation(ent);
        PlayTimedSound(ent.Comp.PowerLossSound, ent);
        _popup.PopupEntity(Loc.GetString("modsuit-popup-power-lost"), ent, ent.Comp.Wearer, PopupType.LargeCaution);
    }

    /// <summary>
    /// Проверяет, хватит ли костюму энергии на включение, и сообщает, чего не хватает.
    /// </summary>
    private bool CheckPower(Entity<ModsuitComponent> ent, EntityUid user, bool quiet)
    {
        if (HasPower(ent))
            return true;

        if (!quiet)
        {
            var reason = TryGetCore(ent, out _) ? "modsuit-popup-no-power" : "modsuit-popup-no-core";
            _popup.PopupEntity(Loc.GetString(reason), ent, user);
        }

        return false;
    }

    /// <summary>
    /// Находит ядро, вставленное в костюм.
    /// </summary>
    public bool TryGetCore(Entity<ModsuitComponent> ent, [NotNullWhen(true)] out Entity<ModsuitCoreComponent>? core)
    {
        core = null;

        if (_itemSlots.GetItemOrNull(ent.Owner, ent.Comp.CoreSlotId) is not { } uid || !_coreQuery.TryComp(uid, out var comp))
            return false;

        core = (uid, comp);
        return true;
    }

    /// <summary>
    /// Находит костюм, который питает это ядро. Ядро, просто лежащее в хранилище костюма, его не питает.
    /// </summary>
    private bool TryGetPoweredSuit(EntityUid core, [NotNullWhen(true)] out Entity<ModsuitComponent>? modsuit)
    {
        modsuit = null;

        if (!_container.TryGetContainingContainer((core, null, null), out var container)
            || !_modsuitQuery.TryComp(container.Owner, out var comp)
            || container.ID != comp.CoreSlotId)
        {
            return false;
        }

        modsuit = (container.Owner, comp);
        return true;
    }

    /// <summary>
    /// Есть ли у костюма хоть какой-то заряд.
    /// </summary>
    public bool HasPower(Entity<ModsuitComponent> ent)
    {
        return TryGetCore(ent, out var core) && (core.Value.Comp.Infinite || GetCharge(ent).Charge > 0f);
    }

    /// <summary>
    /// Есть ли у костюма <paramref name="amount"/> джоулей заряда.
    /// </summary>
    public bool HasCharge(Entity<ModsuitComponent> ent, float amount)
    {
        return amount <= 0f
               || TryGetCore(ent, out var core) && (core.Value.Comp.Infinite || GetCharge(ent).Charge >= amount);
    }

    /// <summary>
    /// Текущий и наибольший заряд костюма в джоулях.
    /// </summary>
    public (float Charge, float MaxCharge) GetCharge(Entity<ModsuitComponent> ent)
    {
        return TryGetCore(ent, out var core) ? _battery.GetCharge(core.Value.Owner) : (0f, 0f);
    }

    /// <summary>
    /// Доля оставшегося заряда от 0 до 1. Бесконечное ядро всегда полное.
    /// </summary>
    public float GetChargeLevel(Entity<ModsuitComponent> ent)
    {
        if (TryGetCore(ent, out var core) && core.Value.Comp.Infinite)
            return 1f;

        var (charge, maxCharge) = GetCharge(ent);
        return maxCharge > 0f ? Math.Clamp(charge / maxCharge, 0f, 1f) : 0f;
    }

    /// <summary>
    /// Через сколько костюм разрядится, если ничего не менять, или null, если заряд не убывает.
    /// </summary>
    public TimeSpan? GetTimeLeft(Entity<ModsuitComponent> ent)
    {
        if (!TryGetCore(ent, out var core)
            || core.Value.Comp.Infinite
            || !_powerCell.TryGetBatteryFromSlotOrEntity(core.Value.Owner, out var battery)
            || battery.Value.Comp.ChargeRate >= 0f)
        {
            return null;
        }

        return TimeSpan.FromSeconds(GetCharge(ent).Charge / -battery.Value.Comp.ChargeRate);
    }

    /// <summary>
    /// Меняет заряд костюма на <paramref name="amount"/> джоулей.
    /// </summary>
    public void ChangeCharge(Entity<ModsuitComponent> ent, float amount)
    {
        if (TryGetCore(ent, out var core) && !core.Value.Comp.Infinite)
            _battery.ChangeCharge(core.Value.Owner, amount);
    }

    /// <summary>
    /// Текущее потребление костюма вместе с модулями в ваттах.
    /// </summary>
    public float GetDraw(Entity<ModsuitComponent> ent)
    {
        var active = ent.Comp.State == ModsuitState.Active;
        var draw = active ? ent.Comp.BaseDraw : 0f;

        foreach (var module in GetModules(ent))
        {
            if (active)
                draw += module.Comp.IdleDraw;

            if (module.Comp.Enabled)
                draw += module.Comp.ActiveDraw;
        }

        return draw;
    }

    private void RefreshDraw(Entity<ModsuitComponent> ent)
    {
        if (TryGetCore(ent, out var core) && _powerCell.TryGetBatteryFromSlotOrEntity(core.Value.Owner, out var battery))
            _battery.RefreshChargeRate(battery.Value.AsNullable());
    }

    /// <summary>
    /// Вставляет предмет из руки в ячейку питания, а занятую ячейку опустошает.
    /// </summary>
    public bool TryUsePowerSlot(Entity<ModsuitComponent> ent, ModsuitPowerSlot slot, EntityUid user)
    {
        if (!CanChangeModules(ent, user) || !TryGetPowerSlot(ent, slot, out var owner, out var itemSlot))
            return false;

        if (itemSlot.Locked)
        {
            _popup.PopupEntity(Loc.GetString("modsuit-popup-retract-first"), ent, user);
            return false;
        }

        return itemSlot.HasItem
            ? _itemSlots.TryEjectToHands(owner.Value, itemSlot, user, excludeUserAudio: true)
            : _itemSlots.TryInsertFromHand(owner.Value, itemSlot, user, excludeUserAudio: true);
    }

    /// <summary>
    /// Ядро держит детали на владельце, поэтому вынуть его можно только из сложенного костюма.
    /// </summary>
    private void RefreshCoreLock(Entity<ModsuitComponent> ent)
    {
        _itemSlots.SetLock(ent.Owner, ent.Comp.CoreSlotId, ent.Comp.State != ModsuitState.Inactive || HasDeployedParts(ent));
    }

    /// <summary>
    /// Находит слот питания: ядро лежит в самом костюме, а батарейка уже в ядре.
    /// </summary>
    public bool TryGetPowerSlot(
        Entity<ModsuitComponent> ent,
        ModsuitPowerSlot slot,
        [NotNullWhen(true)] out EntityUid? owner,
        [NotNullWhen(true)] out ItemSlot? itemSlot)
    {
        owner = null;
        itemSlot = null;

        if (slot == ModsuitPowerSlot.Core)
        {
            owner = ent;
            return _itemSlots.TryGetSlot(ent.Owner, ent.Comp.CoreSlotId, out itemSlot);
        }

        if (!TryGetCore(ent, out var core) || !TryComp<PowerCellSlotComponent>(core, out var cellSlot))
            return false;

        owner = core;
        return _itemSlots.TryGetSlot(core.Value.Owner, cellSlot.CellSlotId, out itemSlot);
    }
}
