using Content.Client._Sunrise.UserInterface.Systems.JoinWindowQueue;
using Content.Client.Lobby;
using Content.Client._Sunrise.Lobby;
using Content.Sunrise.Interfaces.Shared;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controllers;
using Robust.Client.UserInterface.CustomControls;

namespace Content.Client._Sunrise.SponsorTiers;

public sealed partial class SponsorTiersUIController : UIController, IOnStateEntered<SunriseLobbyState>
{
    private const string JoinWindowId = "sunrise-sponsor-tiers";

    [Dependency] private IUserInterfaceManager _uiManager = default!;
    [Dependency] private JoinWindowQueueUIController _joinWindowQueue = default!;

    private SponsorTiersUi _sponsorTiersUi = default!;
    private bool _shown;

    public void OnStateEntered(SunriseLobbyState state)
    {
        if (_shown)
            return;

        _joinWindowQueue.EnqueueWindow(
            JoinWindowId,
            TryOpenQueuedWindow,
            JoinWindowPriority.Sponsors,
            JoinWindowScope.Lobby);
    }

    private BaseWindow? TryOpenQueuedWindow()
    {
        IoCManager.Instance!.TryResolveType<ISharedSponsorsManager>(out var sponsors);

        if (_shown || sponsors == null || sponsors.ClientIsSponsor())
            return null;

        _shown = true;
        OpenWindowInternal();
        return _sponsorTiersUi;
    }

    public void OpenWindow()
    {
        _shown = true;
        _joinWindowQueue.Cancel(JoinWindowId);
        OpenWindowInternal();
    }

    private void OpenWindowInternal()
    {
        EnsureWindow();

        _sponsorTiersUi.OpenCentered();
        _sponsorTiersUi.MoveToFront();
    }

    private void EnsureWindow()
    {
        if (_sponsorTiersUi is { Disposed: false })
            return;

        _sponsorTiersUi = _uiManager.CreateWindow<SponsorTiersUi>();
    }

    public void ToggleWindow()
    {
        EnsureWindow();

        if (_sponsorTiersUi.IsOpen)
        {
            _sponsorTiersUi.Close();
        }
        else
        {
            OpenWindow();
        }
    }
}
