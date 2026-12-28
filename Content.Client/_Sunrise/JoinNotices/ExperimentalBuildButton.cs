using Content.Client._Sunrise.Info;
using Content.Shared._Sunrise.SunriseCCVars;
using Robust.Shared.Configuration;

namespace Content.Client._Sunrise.JoinNotices;

internal sealed class ExperimentalBuildButton : UnreadLinkButton
{
    public ExperimentalBuildButton(IConfigurationManager cfg)
        : base(cfg, SunriseCCVars.ExperimentalBuildNoticeId, SunriseCCVars.ExperimentalBuildReadFeatures)
    {
        Visible = false;
        ToolTip = Loc.GetString("sunrise-experimental-build-window-title");
        Text = Loc.GetString("sunrise-experimental-build-button");
        OnPressed += _ => UserInterfaceManager.GetUIController<ExperimentalBuildNoticeUIController>().ToggleWindow();
    }

    protected override void Refresh(string value)
    {
        var controller = UserInterfaceManager.GetUIController<ExperimentalBuildNoticeUIController>();
        Visible = controller.HasConfiguredNotice;
        SetUnread(Visible && controller.HasUnreadFeatures);
    }
}
