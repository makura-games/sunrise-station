using Content.Shared._Sunrise.Silicons;
using Robust.Client.UserInterface;

namespace Content.Client._Sunrise.Silicons;

public sealed class StationAiBorgsBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    private StationAiBorgsWindow? _window;

    protected override void Open()
    {
        base.Open();
        _window = this.CreateWindow<StationAiBorgsWindow>();
        _window.Selected += target => SendMessage(new StationAiJumpMessage(target));
        _window.Track += target => SendMessage(new StationAiTrackMessage(target));
        _window.Command += (target, command) => SendMessage(new StationAiBorgCommandMessage(target, command));
        if (State != null)
            UpdateState(State);
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);
        if (state is StationAiBorgsState borgs)
            _window?.Populate(borgs);
    }
}
