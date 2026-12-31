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

    /// <summary>Откаты реакций активной школы.</summary>
    public readonly Dictionary<ProtoId<MartialPassivePrototype>, TimeSpan> PassiveCooldowns = new();

    /// <summary>Защищает от повторного запуска эффектов из вложенных событий.</summary>
    public bool Executing;
}

/// <summary>Хранит активное ожидание продолжения комбинации.</summary>
[RegisterComponent]
public sealed partial class MartialPendingComponent : Component
{
    /// <summary>Короткий приём, границы серии и время завершения ожидания.</summary>
    public PendingMartialMove Pending;
}

/// <summary>Сохраняет границы совпадения и срок ожидания.</summary>
public readonly record struct PendingMartialMove(
    ProtoId<MartialMovePrototype> Move,
    int Start,
    int End,
    TimeSpan Deadline);
