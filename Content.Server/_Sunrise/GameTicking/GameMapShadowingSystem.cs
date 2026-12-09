using System.IO;
using Content.Server.GameTicking;
using Content.Shared._Sunrise.SunriseCCVars;
using Robust.Shared.Configuration;
using Robust.Shared.ContentPack;
using Robust.Shared.Utility;

namespace Content.Server._Sunrise.GameTicking;

public sealed partial class GameMapShadowingSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IResourceManager _resourceManager = default!;

    private readonly Dictionary<ResPath, ResPath> _shadowedPaths = new();

    [SubscribeLocalEvent]
    private void OnPreGameMapLoad(PreGameMapLoad ev)
    {
        if (!_cfg.GetCVar(SunriseCCVars.PreventGameMapShadowing))
            return;

        var userData = _resourceManager.UserData;
        var path = ev.GameMap.MapPath.ToRootedPath().Clean();
        if (!userData.Exists(path) || !_resourceManager.ContentFileExists(path))
            return;

        var shadowedPath = new ResPath($"{path}.shadowed");
        for (var index = 1; userData.Exists(shadowedPath); index++)
        {
            shadowedPath = new ResPath($"{path}.{index}.shadowed");
        }

        userData.Rename(path, shadowedPath);
        _shadowedPaths[path] = shadowedPath;
        Log.Warning($"Renamed game map '{path}' in UserData to '{shadowedPath}' because {SunriseCCVars.PreventGameMapShadowing.Name} is enabled.");
    }

    [SubscribeLocalEvent]
    private void OnPostGameMapLoad(PostGameMapLoad ev)
    {
        var path = ev.GameMap.MapPath.ToRootedPath().Clean();
        if (!_shadowedPaths.Remove(path, out var shadowedPath))
            return;

        var userData = _resourceManager.UserData;
        if (userData.Exists(path))
        {
            Log.Warning($"Kept game map '{shadowedPath}' because '{path}' already exists in UserData.");
            return;
        }

        try
        {
            userData.Rename(shadowedPath, path);
            Log.Info($"Restored game map '{path}' in UserData.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Warning($"Failed to restore game map '{shadowedPath}' to '{path}' in UserData: {ex.Message}");
        }
    }
}
