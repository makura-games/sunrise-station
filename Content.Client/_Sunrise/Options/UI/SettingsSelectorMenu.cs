using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;

namespace Content.Client._Sunrise.Options.UI;

/// <summary>
/// Общая точка входа в настройки из шестерёнки лобби.
/// </summary>
public sealed class SettingsSelectorMenu : DefaultWindow
{
    public Button GameSettingsButton { get; }
    public Button SunriseSettingsButton { get; }

    public SettingsSelectorMenu()
    {
        Title = Loc.GetString("sunrise-settings-choose-title");
        Resizable = false;
        MinSize = new(320, 100);
        GameSettingsButton = new Button { Text = Loc.GetString("sunrise-settings-game"), MinHeight = 36 };
        SunriseSettingsButton = new Button { Text = Loc.GetString("sunrise-settings-title"), MinHeight = 36 };
        Contents.AddChild(new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            SeparationOverride = 6,
            Margin = new Thickness(4),
            Children = { GameSettingsButton, SunriseSettingsButton },
        });
    }
}
