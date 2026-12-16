using Content.Client.UserInterface.Controls;
using Content.Shared._Sunrise.Xenobiology.Orders;
using Robust.Client.UserInterface;

namespace Content.Client._Sunrise.Xenobiology.Orders;

public sealed class SlimeOrderConsoleBoundUserInterface : BoundUserInterface
{
    private XenobiologyOrdersMenu? _menu;

    public SlimeOrderConsoleBoundUserInterface(EntityUid owner, Enum uiKey) : base(owner, uiKey)
    {
    }

    protected override void Open()
    {
        base.Open();
        _menu = this.CreateWindow<XenobiologyOrdersMenu>();
        _menu.OnAccept += id => SendMessage(new SlimeOrderAcceptMessage(id));
        _menu.OnSkip += id => SendMessage(new SlimeOrderSkipMessage(id));
        _menu.OnServer += () => SendMessage(new Content.Shared.Research.Components.ConsoleServerSelectionMessage());
        _menu.OnCancel += () => SendMessage(new SlimeOrderCancelMessage());
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);
        if (state is SlimeOrderConsoleBuiState orderState)
            _menu?.UpdateState(orderState);
    }
}
