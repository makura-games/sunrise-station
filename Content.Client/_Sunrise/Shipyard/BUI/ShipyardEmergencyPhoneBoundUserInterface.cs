using Content.Client.UserInterface.Controls;
using Content.Shared._Sunrise.Shipyard.BUI;
using Robust.Client.UserInterface;
using Robust.Shared.Utility;

namespace Content.Client._Sunrise.Shipyard.BUI;

public sealed class ShipyardEmergencyPhoneBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    private SimpleRadialMenu? _menu;

    protected override void Open()
    {
        base.Open();
        _menu = this.CreateWindow<SimpleRadialMenu>();
        if (State is ShipyardEmergencyPhoneInterfaceState state)
            UpdateState(state);
        _menu.OpenOverMouseScreenPosition();
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);
        if (_menu == null || state is not ShipyardEmergencyPhoneInterfaceState phoneState)
            return;

        var buttons = new List<RadialMenuOptionBase>();
        foreach (var shuttle in phoneState.Shuttles)
        {
            buttons.Add(new RadialMenuActionOption<ShipyardEmergencyShuttle>(OnSelected, shuttle)
            {
                IconSpecifier = RadialMenuIconSpecifier.With(new SpriteSpecifier.Rsi(
                    new ResPath("/Textures/Objects/Fun/Instruments/otherinstruments.rsi"), "red_phone")),
                ToolTip = Loc.GetString("shipyard-emergency-phone-option",
                    ("ship", shuttle.Name), ("refund", shuttle.Refund), ("currency", shuttle.Currency),
                    ("percent", phoneState.RefundPercent)),
            });
        }
        _menu.SetButtons(buttons);
    }

    private void OnSelected(ShipyardEmergencyShuttle shuttle)
    {
        SendMessage(new ShipyardEmergencySellMessage(shuttle.Console, shuttle.Shuttle));
        Close();
    }
}
