#nullable enable
using System.Linq;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.IntegrationTests.Tests._Sunrise.Helpers;
using Content.Server.Ghost.Roles;
using Content.Shared.Ghost.Roles;

namespace Content.IntegrationTests.Tests._Sunrise.TribeNests;

/// <summary>
/// Общее для тестов племени: роли, которые видят призраки.
/// </summary>
public abstract class TribeFixture : SurfaceFixture
{
    protected const string Human = "MobHuman";

    [SidedDependency(Side.Server)] private readonly GhostRoleSystem _ghostRole = default!;

    /// <summary>
    /// Яйца этого прототипа, которые призраки видят в списке ролей.
    /// </summary>
    protected GhostRoleInfo[] GetOpenRoles(string egg)
    {
        return _ghostRole.GetGhostRolesInfo(null).Where(role => role.PrototypeId == egg).ToArray();
    }
}
