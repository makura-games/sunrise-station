using Content.Client._Sunrise.Info;
using Content.Shared._Sunrise.SunriseCCVars;
using Robust.Shared.Configuration;

namespace Content.Client._Sunrise.Roadmap;

internal sealed class RoadmapButton : UnreadLinkButton
{
    public RoadmapButton(IConfigurationManager cfg)
        : base(cfg, SunriseCCVars.RoadmapId, SunriseCCVars.RoadmapLastSeenHash)
    {
        Text = Loc.GetString("server-info-roadmap-button");
        OnPressed += _ => UserInterfaceManager.GetUIController<RoadmapUIController>().ToggleRoadmap();
    }

    protected override void Refresh(string value)
    {
        SetUnread(UserInterfaceManager.GetUIController<RoadmapUIController>().HasUnreadChanges);
    }
}
