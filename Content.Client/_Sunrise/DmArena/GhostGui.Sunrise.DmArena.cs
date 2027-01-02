using Content.Client._Sunrise.DmArena;
using Content.Shared._Sunrise.DmArena;
using Robust.Shared.Timing;

#pragma warning disable IDE0130 // partial должен лежать в ванильном namespace
namespace Content.Client.UserInterface.Systems.Ghost.Widgets;

public sealed partial class GhostGui
{
    // Кнопка арены в интерфейсе призрака

    [Dependency] private IEntitySystemManager _dmArenaSystems = default!;
    [Dependency] private IGameTiming _dmArenaTiming = default!;

    private (DmArenaStatusEvent? Status, TimeSpan? Left) _dmArenaShown;

    private void InitializeDmArena()
    {
        IoCManager.InjectDependencies(this);

        DmArenaButton.OnPressed += _ =>
        {
            if (_dmArenaSystems.TryGetEntitySystem(out DmArenaSystem? arena))
                arena.RequestJoin();
        };
    }

    // Состояние читается из системы: подписка из UI-контроллера теряется после переподключения
    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);

        if (!_dmArenaSystems.TryGetEntitySystem(out DmArenaSystem? arena))
            return;

        var status = arena.Status;
        TimeSpan? left = status is { Open: false, OpensAt: { } opensAt }
            ? TimeSpan.FromSeconds(Math.Max(0, Math.Ceiling((opensAt - _dmArenaTiming.CurTime).TotalSeconds)))
            : null;

        if (_dmArenaShown == (status, left))
            return;

        _dmArenaShown = (status, left);
        DmArenaButton.Disabled = !status.Open;

        if (left is { } time)
        {
            DmArenaButton.Text = Loc.GetString(
                "ghost-gui-dm-arena-button-countdown",
                ("minutes", (int) time.TotalMinutes),
                ("seconds", time.ToString("ss")));
            return;
        }

        DmArenaButton.Text = Loc.GetString(
            status.Open ? "ghost-gui-dm-arena-button" : "ghost-gui-dm-arena-button-disabled",
            ("count", status.Count));
    }
}
