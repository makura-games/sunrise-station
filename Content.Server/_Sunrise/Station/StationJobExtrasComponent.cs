using Content.Shared.Access;
using Content.Shared.Roles;
using Robust.Shared.Prototypes;

namespace Content.Server._Sunrise.Station;

/// <summary>
/// Доступ и предметы, которые отдельные роли получают на этой станции сверх обычных.
/// </summary>
[RegisterComponent, Access(typeof(StationJobExtrasSystem))]
public sealed partial class StationJobExtrasComponent : Component
{
    [DataField(required: true)]
    public Dictionary<ProtoId<JobPrototype>, StationJobExtras> Jobs = new();
}

/// <summary>
/// Прибавка одной роли.
/// </summary>
[DataDefinition]
public sealed partial class StationJobExtras
{
    /// <summary>
    /// Доступ сверх того, что даёт роль.
    /// </summary>
    [DataField]
    public HashSet<ProtoId<AccessLevelPrototype>> Access = new();

    /// <summary>
    /// Предметы для рюкзака. Что не поместится, останется в руках.
    /// </summary>
    [DataField]
    public List<EntProtoId> Items = new();
}
