using Content.Shared._Sunrise.Missions;
using JetBrains.Annotations;
using Robust.Client.UserInterface;

namespace Content.Client._Sunrise.Missions.UI;

[UsedImplicitly]
public sealed class StationMissionConsoleBoundUserInterface(EntityUid owner, Enum uiKey)
    : BoundUserInterface(owner, uiKey)
{
    [ViewVariables]
    private StationMissionConsoleWindow? _window;

    protected override void Open()
    {
        base.Open();

        _window = this.CreateWindow<StationMissionConsoleWindow>();
        _window.OnAccept += mission => SendMessage(new StationMissionAcceptMessage(mission));
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);

        if (state is StationMissionConsoleState cast)
            _window?.UpdateState(cast);
    }
}
