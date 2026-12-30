using Content.Shared._Sunrise.SunriseCCVars;
using Content.Shared.Preferences;
using Robust.Shared.Configuration;

// ReSharper disable once CheckNamespace
namespace Content.Server.Spawners.EntitySystems;

public sealed partial class ContainerSpawnPointSystem
{
    [Dependency] private IConfigurationManager _cfg = default!;

    private bool PrefersCryosleep(HumanoidCharacterProfile? profile)
    {
        return profile?.SpawnPriority == SpawnPriorityPreference.Cryosleep &&
            !_cfg.GetCVar(SunriseCCVars.ArrivalsIgnoreSpawnPriority);
    }
}
