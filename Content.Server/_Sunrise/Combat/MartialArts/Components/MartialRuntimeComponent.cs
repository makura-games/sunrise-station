using Content.Shared._Sunrise.Combat.MartialArts.Events;
using Content.Shared._Sunrise.Combat.MartialArts.Prototypes;
using Robust.Shared.Prototypes;

namespace Content.Server._Sunrise.Combat.MartialArts.Components;

[RegisterComponent]
public sealed partial class MartialRuntimeComponent : Component
{
    /// <summary>Неизрасходованные шаги активной школы в порядке ввода.</summary>
    public readonly List<MartialActionContext> History = new();

    /// <summary>Школа сохранённой серии на время недоступности персонажа.</summary>
    public ProtoId<MartialArtPrototype>? SuspendedStyle;

    /// <summary>Откаты принадлежат телу и сохраняются при смене школы.</summary>
    public readonly Dictionary<ProtoId<MartialMovePrototype>, TimeSpan> Cooldowns = new();
    /// <summary>Моменты завершения общих откатов групп приёмов.</summary>
    public readonly Dictionary<string, TimeSpan> GroupCooldowns = new();

    /// <summary>Именованные счётчики активной школы на этом теле.</summary>
    public readonly Dictionary<string, float> Counters = new();
    /// <summary>Значения активной школы для каждой цели владельца компонента.</summary>
    public readonly Dictionary<MartialPairCounterKey, float> PairCounters = new();
}

/// <summary>Имя счётчика и второй участник направленной пары.</summary>
public readonly record struct MartialPairCounterKey(string Name, EntityUid Partner);

/// <summary>Хранит активное ожидание продолжения комбинации.</summary>
[RegisterComponent]
public sealed partial class MartialPendingComponent : Component
{
    /// <summary>Короткий приём, границы серии и время завершения ожидания.</summary>
    public PendingMartialMove Pending;
}

/// <summary>Сохраняет границы совпадения, срок ожидания и однократно вычисленную силу.</summary>
public readonly record struct PendingMartialMove(
    ProtoId<MartialMovePrototype> Move,
    int Start,
    int End,
    TimeSpan Deadline,
    float Power = 1f);
