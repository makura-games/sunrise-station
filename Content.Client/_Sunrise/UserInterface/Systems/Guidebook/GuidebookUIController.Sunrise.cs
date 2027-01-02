using Content.Client._Sunrise.UserInterface.Systems.JoinWindowQueue;
using Robust.Client.UserInterface.CustomControls;

// ReSharper disable once CheckNamespace
namespace Content.Client.UserInterface.Systems.Guidebook;

public sealed partial class GuidebookUIController
{
    private const string NewPlayerGuidebookWindowId = "sunrise-new-player-guidebook";

    [Dependency] private JoinWindowQueueUIController _joinWindowQueue = default!;

    private bool _openingFromQueue;

    private void SunriseEnqueueNewPlayerGuidebook()
    {
        _joinWindowQueue.EnqueueWindow(
            NewPlayerGuidebookWindowId,
            SunriseTryOpenNewPlayerGuidebook,
            JoinWindowPriority.Guidebook,
            JoinWindowScope.Lobby);
    }

    private BaseWindow? SunriseTryOpenNewPlayerGuidebook()
    {
        if (_guideWindow == null || _guideWindow.Disposed || _guideWindow.IsOpen)
            return null;

        _openingFromQueue = true;
        try
        {
            OpenGuidebook();
        }
        finally
        {
            _openingFromQueue = false;
        }

        _guideWindow.RecenterWindow(new(0.5f, 0.5f));
        _guideWindow.SetPositionFirst();
        return _guideWindow;
    }

    private void SunriseOnGuidebookOpened()
    {
        if (!_openingFromQueue)
            _joinWindowQueue.Cancel(NewPlayerGuidebookWindowId);
    }
}
