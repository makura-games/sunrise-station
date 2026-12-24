using Content.Client._Sunrise.Options.UI;

namespace Content.Client.UserInterface.Systems.EscapeMenu;

public sealed partial class OptionsUIController
{
    private SunriseOptionsMenu? _sunriseOptionsWindow;
    private SettingsSelectorMenu? _settingsSelectorWindow;

    public void ToggleSunriseWindow()
    {
        if (_sunriseOptionsWindow is { Disposed: false, IsOpen: true })
        {
            _sunriseOptionsWindow.Close();
            return;
        }

        OpenSunriseWindow();
    }

    public void OpenSunriseWindow()
    {
        if (_sunriseOptionsWindow is not { Disposed: false })
        {
            _sunriseOptionsWindow = UIManager.CreateWindow<SunriseOptionsMenu>();
            _sunriseOptionsWindow.GraphicsPresetApplying += OnGraphicsPresetApplying;
            _sunriseOptionsWindow.GraphicsPresetApplied += OnGraphicsPresetApplied;
        }

        if (!_sunriseOptionsWindow.IsOpen)
        {
            _sunriseOptionsWindow.ReloadValues();
            _sunriseOptionsWindow.OpenCentered();
        }
        _sunriseOptionsWindow.MoveToFront();
    }

    private void OnGraphicsPresetApplying()
    {
        if (_optionsWindow is { Disposed: false, IsOpen: true })
            _optionsWindow.RememberGraphicsOptions();
    }

    private void OnGraphicsPresetApplied()
    {
        if (_optionsWindow is { Disposed: false, IsOpen: true })
            _optionsWindow.ReloadGraphicsOptions();
    }

    public void ToggleSettingsSelector()
    {
        if (_settingsSelectorWindow is not { Disposed: false })
        {
            var selector = UIManager.CreateWindow<SettingsSelectorMenu>();
            selector.GameSettingsButton.OnPressed += _ =>
            {
                selector.Close();
                OpenWindow();
            };
            selector.SunriseSettingsButton.OnPressed += _ =>
            {
                selector.Close();
                OpenSunriseWindow();
            };
            _settingsSelectorWindow = selector;
        }

        if (_settingsSelectorWindow.IsOpen)
            _settingsSelectorWindow.Close();
        else
        {
            _settingsSelectorWindow.OpenCentered();
            _settingsSelectorWindow.MoveToFront();
        }
    }
}
