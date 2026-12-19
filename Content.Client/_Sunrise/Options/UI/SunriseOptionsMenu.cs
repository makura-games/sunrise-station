using Content.Client._Sunrise.Options.UI.Tabs;
using Robust.Client.UserInterface.CustomControls;

namespace Content.Client._Sunrise.Options.UI;

public sealed class SunriseOptionsMenu : DefaultWindow
{
    private readonly ExtraTab _settings;

    internal event Action? GraphicsPresetApplied
    {
        add => _settings.GraphicsPresetApplied += value;
        remove => _settings.GraphicsPresetApplied -= value;
    }

    public SunriseOptionsMenu()
    {
        Title = Loc.GetString("sunrise-settings-title");
        MinSize = new(760, 420);
        SetSize = new(1000, 540);
        Contents.AddChild(_settings = new ExtraTab());
    }

    public void ReloadValues()
    {
        _settings.ReloadValues();
    }
}
