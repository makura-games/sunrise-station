using Content.Shared.Roles;
using Robust.Shared.Prototypes;

namespace Content.Server._Sunrise.Station;

/// <summary>
/// Где появляются роли, для которых на карте станции нет своей точки.
/// </summary>
[RegisterComponent, Access(typeof(JobSpawnFallbackSystem))]
public sealed partial class JobSpawnFallbackComponent : Component
{
    /// <summary>
    /// Роль и роли, чьи точки ей подходят. Действует первая, у которой точка на станции есть.
    /// </summary>
    [DataField(required: true)]
    public Dictionary<ProtoId<JobPrototype>, List<ProtoId<JobPrototype>>> Jobs = new();
}
