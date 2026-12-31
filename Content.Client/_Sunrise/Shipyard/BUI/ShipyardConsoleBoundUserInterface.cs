using Content.Client._Sunrise.Shipyard.UI;
using Content.Shared._Sunrise.Shipyard;
using Content.Shared._Sunrise.Shipyard.BUI;
using Content.Shared._Sunrise.Shipyard.Events;
using Robust.Client.UserInterface;

namespace Content.Client._Sunrise.Shipyard.BUI;

public sealed class ShipyardConsoleBoundUserInterface : BoundUserInterface
{
    private ShipyardConsoleMenu? _menu;

    public ShipyardConsoleBoundUserInterface(EntityUid owner, Enum uiKey) : base(owner, uiKey)
    {
    }

    protected override void Open()
    {
        base.Open();
        _menu = this.CreateWindow<ShipyardConsoleMenu>();
        _menu.OnPurchase += (vesselId, price) => SendMessage(new ShipyardConsolePurchaseMessage(vesselId, price));
        _menu.OnSell += () => SendMessage(new ShipyardConsoleSellMessage());
        _menu.OnWithdraw += () => SendMessage(new ShipyardConsoleWithdrawMessage());
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);
        if (state is ShipyardConsoleInterfaceState shipyardState)
            _menu?.UpdateState(shipyardState);
    }
}
