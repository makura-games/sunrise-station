using Content.Client.Stylesheets;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Configuration;

namespace Content.Client._Sunrise.Info;

internal abstract class UnreadLinkButton(
    IConfigurationManager cfg,
    CVarDef<string> contentId,
    CVarDef<string> readState) : Button
{
    protected override void EnteredTree()
    {
        base.EnteredTree();
        cfg.OnValueChanged(contentId, Refresh, true);
        cfg.OnValueChanged(readState, Refresh);
    }

    protected override void ExitedTree()
    {
        cfg.UnsubValueChanged(contentId, Refresh);
        cfg.UnsubValueChanged(readState, Refresh);
        base.ExitedTree();
    }

    protected void SetUnread(bool unread)
    {
        if (unread)
            AddStyleClass(StyleClass.Negative);
        else
            RemoveStyleClass(StyleClass.Negative);
    }

    protected abstract void Refresh(string value);
}
