using Content.Client.Stylesheets;
using Content.Shared._Sunrise.SunriseCCVars;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Configuration;

namespace Content.Client._Sunrise.JoinNotices;

internal sealed class ExperimentalBuildButton : Button
{
    private readonly IConfigurationManager _cfg = IoCManager.Resolve<IConfigurationManager>();

    public ExperimentalBuildButton()
    {
        Visible = false;
        Text = Loc.GetString("sunrise-experimental-build-button");
        ToolTip = Loc.GetString("sunrise-experimental-build-window-title");
        OnPressed += _ => UserInterfaceManager.GetUIController<ExperimentalBuildNoticeUIController>().ToggleWindow();
    }

    protected override void EnteredTree()
    {
        base.EnteredTree();
        _cfg.OnValueChanged(SunriseCCVars.ExperimentalBuildNoticeId, Refresh, true);
        _cfg.OnValueChanged(SunriseCCVars.ExperimentalBuildReadFeatures, Refresh);
    }

    protected override void ExitedTree()
    {
        _cfg.UnsubValueChanged(SunriseCCVars.ExperimentalBuildNoticeId, Refresh);
        _cfg.UnsubValueChanged(SunriseCCVars.ExperimentalBuildReadFeatures, Refresh);
        base.ExitedTree();
    }

    private void Refresh(string _)
    {
        var controller = UserInterfaceManager.GetUIController<ExperimentalBuildNoticeUIController>();
        Visible = controller.HasConfiguredNotice;
        if (Visible && controller.HasUnreadFeatures)
            AddStyleClass(StyleClass.Negative);
        else
            RemoveStyleClass(StyleClass.Negative);
    }
}
