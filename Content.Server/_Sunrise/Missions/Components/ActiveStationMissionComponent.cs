using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Server._Sunrise.Missions.Components;

/// <summary>
/// Станция выполняет миссию.
/// </summary>
[RegisterComponent, AutoGenerateComponentPause, Access(typeof(StationMissionSystem))]
public sealed partial class ActiveStationMissionComponent : Component
{
    [ViewVariables]
    public ProtoId<StationMissionPrototype> Mission;

    /// <summary>
    /// Места, где цели стояли сначала.
    /// </summary>
    [ViewVariables]
    public List<StationMissionSite> Sites = new();

    /// <summary>
    /// Существующие цели, выполненные и нет.
    /// </summary>
    [ViewVariables]
    public readonly List<EntityUid> Targets = new();

    /// <summary>
    /// Сколько целей выполнено.
    /// </summary>
    [ViewVariables]
    public int Completed;

    /// <summary>
    /// Сколько целей хватит для успеха.
    /// </summary>
    [ViewVariables]
    public int Required;

    /// <summary>
    /// Когда выйдет срок.
    /// </summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan? EndTime;

    /// <summary>
    /// Разумы участников. Тело за время миссии может смениться или остаться без игрока.
    /// </summary>
    [ViewVariables]
    public readonly HashSet<EntityUid> Participants = new();
}
