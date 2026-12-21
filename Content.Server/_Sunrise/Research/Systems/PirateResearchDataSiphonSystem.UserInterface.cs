using Content.Server._Sunrise.Research.Components;
using Content.Server.Power.Components;
using Content.Shared._Sunrise.Research;
using Content.Shared.Power;
using Content.Shared.UserInterface;

namespace Content.Server._Sunrise.Research.Systems;

public sealed partial class PirateResearchDataSiphonSystem
{
    [Dependency] private SharedUserInterfaceSystem _ui = default!;

    private void InitializeUserInterface()
    {
        Subs.BuiEvents<PirateResearchDataSiphonComponent>(PirateResearchDataSiphonUiKey.Key, subs =>
        {
            subs.Event<BoundUIOpenedEvent>(OnUiOpened);
            subs.Event<SetPirateResearchDataSiphonEnabledMessage>(OnSetEnabled);
        });
    }

    private void OnUiOpened(Entity<PirateResearchDataSiphonComponent> siphon, ref BoundUIOpenedEvent args)
    {
        UpdateUserInterface(siphon, force: true);
    }

    private void OnSetEnabled(
        Entity<PirateResearchDataSiphonComponent> siphon,
        ref SetPirateResearchDataSiphonEnabledMessage args)
    {
        if (args.Enabled)
            TryActivate(siphon.AsNullable(), args.Actor);
        else
            TryDeactivate(siphon.AsNullable(), args.Actor);

        UpdateUserInterface(siphon, force: true);
    }

    private void UpdateOpenUserInterfaces()
    {
        var query = EntityQueryEnumerator<PirateResearchDataSiphonComponent>();
        while (query.MoveNext(out var uid, out var siphon))
        {
            if (_ui.IsUiOpen(uid, PirateResearchDataSiphonUiKey.Key))
                UpdateUserInterface((uid, siphon));
        }
    }

    private void UpdateUserInterface(Entity<PirateResearchDataSiphonComponent> siphon, bool force = false)
    {
        if (!_powerQuery.TryComp(siphon, out var power))
            return;

        var active = TryComp<ActivePirateResearchDataSiphonComponent>(siphon, out var activeComponent);
        var charge = active
            ? siphon.Comp.Charge
            : GetEffectiveInactiveCharge(siphon.Comp, power.Powered);
        var now = _timing.CurTime;
        var cycleEta = active
            ? ToEta(activeComponent!.CycleEndsAt - now)
            : (short) -1;
        var cooldownEta = TryComp<PirateResearchDataSiphonCooldownComponent>(siphon, out var cooldown) &&
                          cooldown.EndsAt > now
            ? ToEta(cooldown.EndsAt - now)
            : (short) -1;
        var batteryEta = GetBatteryEta(siphon.Comp, charge, power.Powered, active);
        var status = GetUiStatus(siphon);
        var powerStatus = GetUiPowerStatus(charge, power.Powered, active);
        var state = new PirateResearchDataSiphonBuiState(
            active,
            (byte) Math.Clamp(MathF.Round(charge * byte.MaxValue), 0f, byte.MaxValue),
            powerStatus,
            ToShort(power.PowerReceived),
            ToShort(power.Load),
            batteryEta,
            cycleEta,
            cooldownEta,
            status);

        if (!force && UiStatesEqual(siphon.Comp.LastUiState, state))
            return;

        siphon.Comp.LastUiState = state;
        _ui.SetUiState(siphon.Owner, PirateResearchDataSiphonUiKey.Key, state);
    }

    private PirateResearchDataSiphonStatus GetUiStatus(EntityUid siphon)
    {
        if (HasComp<PirateResearchDataSiphonAwaitingPaymentComponent>(siphon))
            return PirateResearchDataSiphonStatus.AwaitingPayment;
        if (HasComp<BrokenPirateResearchDataSiphonComponent>(siphon))
            return PirateResearchDataSiphonStatus.Destroyed;
        if (HasComp<ActivePirateResearchDataSiphonComponent>(siphon))
            return PirateResearchDataSiphonStatus.Active;
        return PirateResearchDataSiphonStatus.Off;
    }

    private static PowerChargePowerStatus GetUiPowerStatus(float charge, bool powered, bool active)
    {
        if (active && !powered)
            return PowerChargePowerStatus.Discharging;
        if (!powered)
            return PowerChargePowerStatus.Off;
        return charge >= 1f ? PowerChargePowerStatus.FullyCharged : PowerChargePowerStatus.Charging;
    }

    private static short GetBatteryEta(
        PirateResearchDataSiphonComponent siphon,
        float charge,
        bool powered,
        bool active)
    {
        if (active && !powered)
            return ToEta(TimeSpan.FromSeconds(charge * siphon.BatteryDuration.TotalSeconds));
        if (!active && powered && charge < 1f)
            return ToEta(TimeSpan.FromSeconds((1f - charge) * siphon.RechargeDuration.TotalSeconds));
        return -1;
    }

    private static short ToEta(TimeSpan duration)
    {
        return (short) Math.Clamp((int) Math.Ceiling(Math.Max(0d, duration.TotalSeconds)), 0, short.MaxValue);
    }

    private static short ToShort(float value)
    {
        return (short) Math.Clamp((int) MathF.Round(value), short.MinValue, short.MaxValue);
    }

    private static bool UiStatesEqual(
        PirateResearchDataSiphonBuiState? first,
        PirateResearchDataSiphonBuiState second)
    {
        return first != null &&
               first.Enabled == second.Enabled &&
               first.Charge == second.Charge &&
               first.PowerStatus == second.PowerStatus &&
               first.PowerDraw == second.PowerDraw &&
               first.PowerDrawMax == second.PowerDrawMax &&
               first.BatteryEtaSeconds == second.BatteryEtaSeconds &&
               first.CycleEtaSeconds == second.CycleEtaSeconds &&
               first.CooldownEtaSeconds == second.CooldownEtaSeconds &&
               first.Status == second.Status;
    }
}
