using Content.Shared._Sunrise.DmArena;

namespace Content.Client._Sunrise.DmArena;

public sealed partial class DmArenaSystem : EntitySystem
{
    // Клиентская часть: статус арены и окна предложений

    private DmArenaChoiceWindow? _window;

    /// <summary>
    /// Последний статус арены от сервера.
    /// </summary>
    public DmArenaStatusEvent Status { get; private set; } = new(0, false, null);

    /// <summary>
    /// Закрывает окно предложения.
    /// </summary>
    public override void Shutdown()
    {
        base.Shutdown();
        _window?.Close();
    }

    /// <summary>
    /// Отправляет запрос на вход; решает сервер.
    /// </summary>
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
            ev.HasBody ? "dm-arena-exit-return" : "dm-arena-exit-ghost",
            stay => RaiseNetworkEvent(new DmArenaExitChoiceEvent(stay)));
    }

    private void ShowChoice(LocId title, LocId text, LocId accept, LocId decline, Action<bool> onChoice)
    {
        _window?.Close();
        _window = new DmArenaChoiceWindow(title, text, accept, decline, onChoice);
        _window.OpenCentered();
    }
}
