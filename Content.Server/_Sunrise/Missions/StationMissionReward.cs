namespace Content.Server._Sunrise.Missions;

/// <summary>
/// Награда станции за выполненную миссию.
/// </summary>
/// <remarks>
/// Станция может не иметь нужного компонента: такая награда молча пропускается и не мешает остальным.
/// </remarks>
[ImplicitDataDefinitionForInheritors]
public abstract partial class StationMissionReward
{
    /// <summary>
    /// Выдаёт награду.
    /// </summary>
    public abstract void Apply(in StationMissionRewardArgs args);
}

/// <param name="Station">Станция, выполнившая миссию.</param>
/// <param name="Participants">Тела участников, доживших до конца миссии.</param>
/// <param name="EntityManager">Доступ к сущностям и системам.</param>
public readonly record struct StationMissionRewardArgs(
    EntityUid Station,
    IReadOnlyCollection<EntityUid> Participants,
    IEntityManager EntityManager);
