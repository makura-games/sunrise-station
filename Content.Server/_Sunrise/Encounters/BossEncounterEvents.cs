namespace Content.Server._Sunrise.Encounters;

/// <summary>
/// Босс проснулся и вступил в бой. Возвращение игроков к уже начатому бою этого события не вызывает.
/// Приходит боссу и всем системам.
/// </summary>
[ByRefEvent]
public readonly record struct BossFightStartedEvent(EntityUid Boss);

/// <summary>
/// Бой проигран: босс полностью вылечился и снова уснул. Приходит боссу и всем системам.
/// </summary>
[ByRefEvent]
public readonly record struct BossFightResetEvent(EntityUid Boss);

/// <summary>
/// Босс убит. Приходит боссу и всем системам.
/// </summary>
/// <param name="Boss">Убитый босс.</param>
/// <param name="Participants">Тела игроков, недавно бывших в бою, в том числе погибших. Список может быть пуст.</param>
[ByRefEvent]
public readonly record struct BossDefeatedEvent(EntityUid Boss, List<EntityUid> Participants);
