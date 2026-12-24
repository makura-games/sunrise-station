namespace Content.Server._Sunrise.Missions.Components;

/// <summary>
/// Цель идущей миссии. Появляется у сущностей с компонентом условия и исчезает вместе с миссией.
/// </summary>
[RegisterComponent, Access(typeof(StationMissionSystem))]
public sealed partial class MissionTargetComponent : Component
{
    /// <summary>
    /// Станция, которая выполняет миссию.
    /// </summary>
    [ViewVariables]
    public EntityUid Station;

    /// <summary>
    /// Запись миссии, по которой поставлена цель.
    /// </summary>
    [ViewVariables]
    public StationMissionTargetEntry Entry = default!;

    /// <summary>
    /// Подпись метки на картах станции, уже переведённая.
    /// </summary>
    [ViewVariables]
    public string Marker = string.Empty;

    [ViewVariables]
    public bool Completed;
}
