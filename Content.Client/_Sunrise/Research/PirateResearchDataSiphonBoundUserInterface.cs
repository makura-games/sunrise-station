using Content.Client.Power.PowerCharge;
using Content.Shared._Sunrise.Research;
using Content.Shared.Power;
using Robust.Client.UserInterface;

namespace Content.Client._Sunrise.Research;

public sealed class PirateResearchDataSiphonBoundUserInterface : BoundUserInterface
{
    [ViewVariables]
    private PowerChargeWindow? _window;

    public PirateResearchDataSiphonBoundUserInterface(EntityUid owner, Enum uiKey) : base(owner, uiKey)
    {
    }

    protected override void Open()
    {
        base.Open();
        _window = this.CreateWindow<PowerChargeWindow>();
        _window.UpdateWindow(Owner,
            SetEnabled,
            Loc.GetString("pirate-research-data-siphon-ui-title"));
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);
        if (_window == null || state is not PirateResearchDataSiphonBuiState siphonState)
            return;

        _window.UpdateState(ToPowerChargeState(siphonState));
        _window.SetTimerRows(siphonState.CycleEtaSeconds, siphonState.CooldownEtaSeconds);
        _window.SetStatus(Loc.GetString(siphonState.Status switch
        {
            PirateResearchDataSiphonStatus.Off => "pirate-research-data-siphon-ui-status-off",
            PirateResearchDataSiphonStatus.Active => "pirate-research-data-siphon-ui-status-active",
            PirateResearchDataSiphonStatus.Destroyed => "pirate-research-data-siphon-ui-status-destroyed",
            PirateResearchDataSiphonStatus.AwaitingPayment => "pirate-research-data-siphon-ui-status-awaiting-payment",
            _ => throw new ArgumentOutOfRangeException(),
        }));
    }

    public static PowerChargeState ToPowerChargeState(PirateResearchDataSiphonBuiState state)
    {
        return new PowerChargeState(
            state.Enabled,
            state.Charge,
            state.PowerStatus,
            state.PowerDraw,
            state.PowerDrawMax,
            state.BatteryEtaSeconds);
    }

    private void SetEnabled(bool enabled)
    {
        SendMessage(new SetPirateResearchDataSiphonEnabledMessage(enabled));
    }
}
