using Content.Shared._Sunrise.Silicons;
using Robust.Client.UserInterface;

namespace Content.Client._Sunrise.Silicons;

public sealed class StationAiNavigationBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    private StationAiNavigationWindow? _window;

    protected override void Open()
    {
        base.Open();
        _window = this.CreateWindow<StationAiNavigationWindow>();
        _window.Selected += target => SendMessage(new StationAiJumpMessage(target));
        if (State != null)
            UpdateState(State);
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);
        if (state is StationAiNavigationState navigation)
            _window?.Populate(navigation);
    }
}
