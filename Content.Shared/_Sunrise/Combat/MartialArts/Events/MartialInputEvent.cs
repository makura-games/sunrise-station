using Content.Shared._Sunrise.Combat.MartialArts.Conditions;
using Content.Shared._Sunrise.Combat.MartialArts.Prototypes;

namespace Content.Shared._Sunrise.Combat.MartialArts.Events;

/// <summary>Шаг серии и его триггер относятся к одному действию с общим идентификатором.</summary>
public readonly record struct MartialActionContext(
    long ActionId,
    TimeSpan Time,
    EntityUid User,
    EntityUid? Target,
    EntityUid Source,
    MartialInput Kind,
    MartialTrigger Trigger,
    CombatParticipant UserState,
    CombatParticipant? TargetState,
    SunriseGrabStage? PreviousStage,
    SunriseGrabStage? Stage,
    bool Wide,
    bool DealtDamage)
{
    public bool StageChanged => PreviousStage != Stage;
}

[ByRefEvent]
public readonly record struct MartialInputEvent(MartialActionContext Context);

/// <summary>Сервер выбрал приём. Контекст относится к последнему шагу совпавшей серии.</summary>
[ByRefEvent]
public record struct MartialMoveMatchedEvent(MartialMovePrototype Move, MartialActionContext Context)
{
    /// <summary>Рассчитанная сервером сила приёма.</summary>
    public float Power { get; init; } = 1f;

    /// <summary>Подписчик может отклонить приём до списания отката и расходования истории.</summary>
    public bool Succeeded = true;
}
