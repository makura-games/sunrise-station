using Robust.Client.UserInterface.Controls;

namespace Content.Client._Sunrise.Options.UI;

public sealed class SettingsPreviewPanel : BoxContainer
{
    internal readonly BoxContainer Header = new();

    public SettingsPreviewPanel()
    {
        Orientation = LayoutOrientation.Vertical;
        SeparationOverride = 6;
        Visible = false;
    }

    internal void Open()
    {
        Visible = true;
        Header.AddChild(new Label
        {
            Text = Loc.GetString("sunrise-settings-sample"),
            StyleClasses = { "LabelKeyText" },
            HorizontalExpand = true,
        });
        AddChild(Header);
    }

    internal void Close()
    {
        Visible = false;
        Header.RemoveAllChildren();
        RemoveAllChildren();
    }
}
