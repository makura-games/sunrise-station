using Content.Server._Sunrise.Planets;
using Robust.Shared.Prototypes;

namespace Content.Server._Sunrise.Missions;

/// <summary>
/// Миссия, которую экипаж берёт с доски: цели на планете, срок и награды.
/// </summary>
[Prototype]
public sealed partial class StationMissionPrototype : IPrototype
{
    /// <inheritdoc/>
    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField(required: true)]
    public LocId Name;

    [DataField(required: true)]
    public LocId Description;

    /// <summary>
    /// Кого стоит позвать с собой. Только подсказка: состав группы никто не проверяет.
    /// </summary>
    [DataField(required: true)]
    public LocId Crew;

    /// <summary>
    /// Что получит станция.
    /// </summary>
    [DataField(required: true)]
    public LocId RewardDescription;

    /// <summary>
    /// Вес при выборе следующего предложения.
    /// </summary>
    [DataField]
    public float Weight = 1f;

    /// <summary>
    /// Сколько игроков должно быть на сервере, чтобы миссию предложили.
    /// </summary>
    [DataField]
    public int MinPlayers;

    /// <summary>
    /// С какого времени раунда миссию можно предложить.
    /// </summary>
    [DataField]
    public TimeSpan EarliestRoundTime;

    /// <summary>
    /// Сколько раз за раунд миссию можно выполнить. Без значения не ограничено, провалы не считаются.
    /// </summary>
    [DataField]
    public int? MaxCompletions;

    /// <summary>
    /// Срок с момента, когда миссию взяли. Без значения бессрочная.
    /// </summary>
    [DataField]
    public TimeSpan? TimeLimit;

    /// <summary>
    /// Что поставить на планете.
    /// </summary>
    [DataField(required: true)]
    public List<StationMissionTargetEntry> Targets = new();

    /// <summary>
    /// Сколько целей хватит для успеха. Без значения нужны все.
    /// </summary>
    [DataField]
    public int? RequiredTargets;

    /// <summary>
    /// Награды станции.
    /// </summary>
    [DataField]
    public List<StationMissionReward> Rewards = new();

    /// <summary>
    /// Тикеты каждому выжившему участнику.
    /// </summary>
    [DataField]
    public int ParticipantTickets;

    /// <summary>
    /// Насколько близко к цели нужно побывать, чтобы считаться участником.
    /// </summary>
    [DataField]
    public float ParticipantRange = 20f;
}

/// <summary>
/// Одна или несколько одинаковых точек интереса, в которых стоят цели миссии.
/// </summary>
[DataDefinition]
public sealed partial class StationMissionTargetEntry
{
    /// <summary>
    /// Точка интереса. Целью становится каждая её сущность с компонентом условия,
    /// например <see cref="Components.MissionTargetDestroyedComponent"/>.
    /// </summary>
    [DataField(required: true)]
    public ProtoId<PlanetPoiPrototype> Poi;

    /// <summary>
    /// Сколько таких точек поставить.
    /// </summary>
    [DataField]
    public int Count = 1;

    /// <summary>
    /// Насколько далеко от первого места миссии могут стоять эти точки. Без значения место любое.
    /// </summary>
    [DataField]
    public float? ClusterRadius;

    /// <summary>
    /// Подпись метки на картах станции.
    /// </summary>
    [DataField(required: true)]
    public LocId Marker;

    /// <summary>
    /// Нужна ли цель только самой миссии. Такие цели исчезают, если к концу миссии остались невыполненными.
    /// Остальные стоят в мире и дальше.
    /// </summary>
    [DataField]
    public bool Temporary;
}
