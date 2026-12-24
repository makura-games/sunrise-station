using Robust.Shared.Serialization;

namespace Content.Shared._Sunrise.Missions;

[Serializable, NetSerializable]
public enum StationMissionConsoleUiKey : byte
{
    Key,
}

/// <summary>
/// Почему на доске может не быть предложений.
/// </summary>
[Serializable, NetSerializable]
public enum StationMissionBoardStatus : byte
{
    /// <summary>
    /// Доска работает: предложения есть или скоро появятся.
    /// </summary>
    Open,

    /// <summary>
    /// Вокруг станции нет планеты, выходить некуда.
    /// </summary>
    NoPlanet,

    /// <summary>
    /// Скоро эвакуация, новых миссий до конца смены не будет.
    /// </summary>
    Evacuation,
}

/// <summary>
/// Где ждёт цель, если смотреть от станции.
/// </summary>
/// <param name="Distance">Расстояние от корпуса в тайлах.</param>
/// <param name="Direction">Сторона света по карте станции.</param>
[Serializable, NetSerializable]
public readonly record struct StationMissionSiteInfo(int Distance, Direction Direction);

/// <summary>
/// Всё, что доска показывает о миссии.
/// </summary>
/// <remarks>Прототип миссии знает только сервер, поэтому тексты приходят отдельными ключами.</remarks>
[Serializable, NetSerializable]
public sealed class StationMissionInfo(
    string id,
    LocId name,
    LocId description,
    LocId crew,
    LocId reward,
    int tickets,
    TimeSpan? timeLimit,
    List<StationMissionSiteInfo> sites)
{
    public readonly string Id = id;
    public readonly LocId Name = name;
    public readonly LocId Description = description;
    public readonly LocId Crew = crew;
    public readonly LocId Reward = reward;

    /// <summary>
    /// Тикеты каждому участнику.
    /// </summary>
    public readonly int Tickets = tickets;

    public readonly TimeSpan? TimeLimit = timeLimit;

    /// <summary>
    /// Места целей, ближайшее первым.
    /// </summary>
    public readonly List<StationMissionSiteInfo> Sites = sites;
}

/// <summary>
/// Взятая миссия и то, как она продвигается.
/// </summary>
[Serializable, NetSerializable]
public sealed class StationMissionProgress(StationMissionInfo mission, int completed, int required, TimeSpan? endTime)
{
    public readonly StationMissionInfo Mission = mission;
    public readonly int Completed = completed;
    public readonly int Required = required;
    public readonly TimeSpan? EndTime = endTime;
}

[Serializable, NetSerializable]
public sealed class StationMissionConsoleState(
    StationMissionBoardStatus status,
    List<StationMissionInfo> offers,
    StationMissionProgress? active,
    TimeSpan? nextOffers) : BoundUserInterfaceState
{
    public readonly StationMissionBoardStatus Status = status;
    public readonly List<StationMissionInfo> Offers = offers;
    public readonly StationMissionProgress? Active = active;

    /// <summary>
    /// Когда закончится перерыв после прошлой миссии. Без значения перерыва нет.
    /// </summary>
    public readonly TimeSpan? NextOffers = nextOffers;
}

/// <summary>
/// Игрок берёт миссию с доски.
/// </summary>
[Serializable, NetSerializable]
public sealed class StationMissionAcceptMessage(string mission) : BoundUserInterfaceMessage
{
    public readonly string Mission = mission;
}
