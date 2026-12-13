using Content.Client.Eui;
using Content.Shared._Sunrise.DmArena;
using Content.Shared.Eui;
using JetBrains.Annotations;

namespace Content.Client._Sunrise.DmArena;

[UsedImplicitly]
public sealed class DmArenaKitEui : BaseEui
{
    private readonly DmArenaKitWindow _window = new();

    public DmArenaKitEui()
    {
        _window.OnSubmit += (items, save) => SendMessage(new DmArenaKitMessage(items, save));
        _window.OnClose += () => SendMessage(new CloseEuiMessage());
    }

    public override void Opened()
    {
        _window.OpenCentered();
    }

    public override void Closed()
    {
        _window.Close();
    }

    public override void HandleState(EuiStateBase state)
    {
        if (state is DmArenaKitEuiState kit)
            _window.SetState(kit);
    }
}
