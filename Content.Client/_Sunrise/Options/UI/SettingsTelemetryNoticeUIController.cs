using Content.Client._Sunrise.UserInterface.Systems.JoinWindowQueue;
using Content.Client.Lobby;
using Content.Shared._Sunrise.SunriseCCVars;
using Robust.Client.UserInterface.Controllers;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.Configuration;

namespace Content.Client._Sunrise.Options.UI;

/// <summary>
/// Один раз показывает в лобби уведомление о сборе настроек, если сбор включён на сервере.
/// </summary>
public sealed partial class SettingsTelemetryNoticeUIController : UIController,
    IOnStateEntered<LobbyState>,
    IOnStateExited<LobbyState>
{
    private const string JoinWindowId = "sunrise-settings-telemetry";

    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private JoinWindowQueueUIController _joinWindowQueue = default!;

    private SettingsTelemetryNoticeWindow? _window;
    private bool _inLobby;

    public override void Initialize()
    {
        base.Initialize();

        _cfg.OnValueChanged(SunriseCCVars.SettingsTelemetryEnabled, OnEnabledChanged);
    }

    public void OnStateEntered(LobbyState state)
    {
        _inLobby = true;
        TryEnqueueNotice();
    }

    public void OnStateExited(LobbyState state)
    {
        _inLobby = false;
        CancelNotice();
    }

    private void OnEnabledChanged(bool enabled)
    {
        if (enabled)
            TryEnqueueNotice();
        else
            CancelNotice();
    }

    private void TryEnqueueNotice()
    {
        if (!ShouldShow())
            return;

        _joinWindowQueue.EnqueueWindow(
            JoinWindowId,
            TryOpenQueuedNotice,
            JoinWindowPriority.Privacy,
            JoinWindowScope.Lobby);
    }

    private BaseWindow? TryOpenQueuedNotice()
    {
        if (_window != null || !ShouldShow())
            return null;

        _window = new SettingsTelemetryNoticeWindow(_cfg.GetCVar(SunriseCCVars.SettingsTelemetryRetentionDays));
        _window.OnClose += OnWindowClosed;
        _window.OpenCentered();
        return _window;
    }

    private bool ShouldShow()
    {
        return _inLobby &&
               _cfg.GetCVar(SunriseCCVars.SettingsTelemetryEnabled) &&
               !_cfg.GetCVar(SunriseCCVars.SettingsTelemetryNoticeSeen);
    }

    private void OnWindowClosed()
    {
        _window = null;
        _cfg.SetCVar(SunriseCCVars.SettingsTelemetryNoticeSeen, true);
        _cfg.SaveToFile();
    }

    // Окно закрывает не игрок, поэтому уведомление не считается прочитанным и появится в следующий раз.
    private void CancelNotice()
    {
        _joinWindowQueue.Cancel(JoinWindowId);
        if (_window == null)
            return;

        _window.OnClose -= OnWindowClosed;
        _window.Close();
        _window = null;
    }
}
