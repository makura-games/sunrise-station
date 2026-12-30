using Content.Client.Lobby;
using Content.Client.UserInterface.Systems.Info;
using Content.Shared._Sunrise.SunriseCCVars;
using Robust.Client.UserInterface.Controllers;
using Robust.Shared.Configuration;

namespace Content.Client._Sunrise.Options.UI;

/// <summary>
/// Один раз показывает в лобби уведомление о сборе настроек, если сбор включён на сервере.
/// Окно ждёт закрытия правил и приглашения в обучение, чтобы не накладываться на них.
/// </summary>
public sealed partial class SettingsTelemetryNoticeUIController : UIController,
    IOnStateEntered<LobbyState>,
    IOnStateExited<LobbyState>
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private InfoUIController _info = default!;

    private SettingsTelemetryNoticeWindow? _window;
    private bool _inLobby;

    public override void Initialize()
    {
        base.Initialize();

        _info.RulesInformationUpdated += UpdateNotice;
        _info.RulesPopupClosed += UpdateNotice;
        _cfg.OnValueChanged(SunriseCCVars.TutorialPromptSeen, _ => UpdateNotice());
        _cfg.OnValueChanged(SunriseCCVars.SettingsTelemetryEnabled, _ => UpdateNotice());
    }

    public void OnStateEntered(LobbyState state)
    {
        _inLobby = true;
        UpdateNotice();
    }

    public void OnStateExited(LobbyState state)
    {
        _inLobby = false;
        UpdateNotice();
    }

    private void UpdateNotice()
    {
        if (!_inLobby || !_cfg.GetCVar(SunriseCCVars.SettingsTelemetryEnabled))
        {
            CloseWithoutConfirmation();
            return;
        }

        if (_window != null ||
            _cfg.GetCVar(SunriseCCVars.SettingsTelemetryNoticeSeen) ||
            !_cfg.GetCVar(SunriseCCVars.TutorialPromptSeen) ||
            !_info.HasRulesInformation ||
            _info.IsRulesPopupOpen)
        {
            return;
        }

        _window = new SettingsTelemetryNoticeWindow(_cfg.GetCVar(SunriseCCVars.SettingsTelemetryRetentionDays));
        _window.OnClose += OnWindowClosed;
        _window.OpenCentered();
    }

    private void OnWindowClosed()
    {
        _window = null;
        _cfg.SetCVar(SunriseCCVars.SettingsTelemetryNoticeSeen, true);
        _cfg.SaveToFile();
    }

    // Игрок мог не успеть прочитать текст, поэтому в следующий раз окно откроется снова.
    private void CloseWithoutConfirmation()
    {
        if (_window == null)
            return;

        _window.OnClose -= OnWindowClosed;
        _window.Close();
        _window = null;
    }
}
