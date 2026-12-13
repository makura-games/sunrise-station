using Content.Shared._Sunrise.DmArena;

namespace Content.Client._Sunrise.DmArena;

/// <summary>
/// Состояние арены для кнопки призрака и окна предложений.
/// </summary>
public sealed partial class DmArenaSystem : EntitySystem
{
    private DmArenaChoiceWindow? _window;

    public DmArenaStatusEvent Status { get; private set; } = new(0, false, null);

    public override void Shutdown()
    {
        base.Shutdown();
        _window?.Close();
    }

    public void RequestJoin()
    {
        RaiseNetworkEvent(new DmArenaJoinRequestEvent());
    }

    [SubscribeNetworkEvent]
    private void OnStatus(DmArenaStatusEvent ev)
    {
        Status = ev;
    }

    [SubscribeNetworkEvent]
    private void OnRevivalOffer(DmArenaRevivalOfferEvent ev)
    {
        ShowChoice(
            "dm-arena-revival-title",
            "dm-arena-revival-offer",
            "dm-arena-revival-accept",
            "dm-arena-revival-decline",
            accepted =>
            {
                if (accepted)
                    RaiseNetworkEvent(new DmArenaRevivalAcceptEvent());
            });
    }

    [SubscribeNetworkEvent]
    private void OnExitOffer(DmArenaExitOfferEvent ev)
    {
        ShowChoice(
            "dm-arena-exit-title",
            "dm-arena-exit-offer",
            "dm-arena-exit-stay",
            "dm-arena-exit-return",
            stay => RaiseNetworkEvent(new DmArenaExitChoiceEvent(stay)));
    }

    private void ShowChoice(LocId title, LocId text, LocId accept, LocId decline, Action<bool> onChoice)
    {
        _window?.Close();
        _window = new DmArenaChoiceWindow(title, text, accept, decline, onChoice);
        _window.OpenCentered();
    }
}
