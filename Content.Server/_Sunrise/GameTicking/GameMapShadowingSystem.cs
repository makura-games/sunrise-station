using System.IO;
using Content.Server.GameTicking;
using Content.Shared._Sunrise.SunriseCCVars;
using Robust.Shared.Configuration;
using Robust.Shared.ContentPack;
using Robust.Shared.Utility;

namespace Content.Server._Sunrise.GameTicking;

/// <summary>
/// При включённой защите временно переименовывает одноимённый файл в UserData, чтобы загрузить карту из ресурсов.
/// После успешной загрузки пытается вернуть файлу исходное имя.
/// </summary>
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

        if (!TryRename(path, shadowedPath))
            throw new IOException($"Game map '{path}' could not be renamed in UserData, loading aborted.");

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

        if (TryRename(shadowedPath, path))
            Log.Info($"Restored game map '{path}' in UserData.");
    }

    private bool TryRename(ResPath oldPath, ResPath newPath)
    {
        try
        {
            _resourceManager.UserData.Rename(oldPath, newPath);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            Log.Warning($"Failed to rename game map '{oldPath}' to '{newPath}' in UserData: {ex.Message}");
            return false;
        }
    }
}
