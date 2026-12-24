using Content.Client._Sunrise.UserInterface.Systems.JoinWindowQueue;
using Content.Client._Sunrise.Lobby;
using Content.Client.Lobby;
using Content.Shared._Sunrise.Roadmap;
using Content.Shared._Sunrise.SunriseCCVars;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controllers;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.Configuration;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.Client._Sunrise.Roadmap;

public sealed partial class RoadmapUIController : UIController, IOnStateEntered<SunriseLobbyState>
{
    private const string JoinWindowId = "sunrise-roadmap";

    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IPrototypeManager _prototype = default!;
    [Dependency] private JoinWindowQueueUIController _joinWindowQueue = default!;
    [UISystemDependency] private readonly RoadmapSystem _roadmap = default!;

    private Roadmap? _window;

    public bool HasUnreadChanges => GetUnreadHash() != null;

    private string? GetUnreadHash()
    {
        var roadmapId = _cfg.GetCVar(SunriseCCVars.RoadmapId);
        if (!_prototype.Resolve<RoadmapVersionsPrototype>(roadmapId, out var roadmapVersions))
            return null;

        var hash = ComputeHash(roadmapVersions);
        return hash == _cfg.GetCVar(SunriseCCVars.RoadmapLastSeenHash) ? null : hash;
    }

    public void OnStateEntered(SunriseLobbyState state)
    {
        _roadmap.RequestLikes();

        if (_window != null || !HasUnreadChanges)
            return;

        _joinWindowQueue.EnqueueWindow(
            JoinWindowId,
            TryOpenQueuedRoadmap,
            JoinWindowPriority.Roadmap,
            JoinWindowScope.Lobby);
    }

    public void ToggleRoadmap()
    {
        if (_window != null)
        {
            _window.Close();
            return;
        }

        _joinWindowQueue.Cancel(JoinWindowId);
        OpenRoadmap(GetUnreadHash());
    }

    private BaseWindow? TryOpenQueuedRoadmap()
    {
        if (_window != null || GetUnreadHash() is not { } currentHash)
            return null;

        OpenRoadmap(currentHash);
        return _window;
    }

    private void OpenRoadmap(string? unreadHash)
    {
        _window = new Roadmap();
        _window.OnClose += () => _window = null;
        _window.OpenCentered();

        if (unreadHash == null)
            return;

        _cfg.SetCVar(SunriseCCVars.RoadmapLastSeenHash, unreadHash);
        _cfg.SaveToFile();
    }

    private static string ComputeHash(RoadmapVersionsPrototype proto)
    {
        var hash = new JoinWindowHashBuilder();
        hash.AppendField(proto.ID);
        hash.AppendField(proto.Fork);
        foreach (var group in proto.Versions)
        {
            hash.AppendField(group.Name);
            foreach (var goal in group.Goals)
            {
                hash.AppendField(goal.Id);
                hash.AppendField(goal.Name);
                hash.AppendField(goal.Desc);
                hash.AppendField(((int)goal.State).ToString());
            }
        }

        return hash.ComputeHash();
    }
}
