namespace Content.Client.Silicons.Laws.Ui;

public sealed partial class SiliconLawMenu
{
    internal void UpdateAiLink(string? name)
    {
        AiLinkPanel.Visible = name != null;
        if (name == null)
            return;

        AiLinkLabel.FontColorOverride = name.Length == 0 ? Color.Orange : Color.LightSkyBlue;
        AiLinkLabel.Text = AiLinkLabel.ToolTip = name.Length == 0
            ? Loc.GetString("station-ai-laws-disconnected")
            : Loc.GetString("station-ai-laws-parent", ("name", name));
    }
}
