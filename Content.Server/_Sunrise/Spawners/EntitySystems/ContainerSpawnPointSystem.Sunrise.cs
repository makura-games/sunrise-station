using Content.Shared._Sunrise.SunriseCCVars;
using Robust.Shared.Configuration;

// ReSharper disable once CheckNamespace
namespace Content.Server.Spawners.EntitySystems;

public sealed partial class ContainerSpawnPointSystem
{
    [Dependency] private IConfigurationManager _cfg = default!;

    private bool _ignoreSpawnPriority;

    private void InitializeSunrise()
    {
        Subs.CVar(_cfg, SunriseCCVars.ArrivalsIgnoreSpawnPriority, value => _ignoreSpawnPriority = value, true);
    }
}
