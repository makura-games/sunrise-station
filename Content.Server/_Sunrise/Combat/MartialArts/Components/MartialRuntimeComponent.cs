using Content.Shared._Sunrise.Combat.MartialArts.Events;
using Content.Shared._Sunrise.Combat.MartialArts.Prototypes;
using Robust.Shared.Prototypes;

namespace Content.Server._Sunrise.Combat.MartialArts.Components;

[RegisterComponent]
public sealed partial class MartialRuntimeComponent : Component
{
    /// <summary>Неизрасходованные шаги активной школы в порядке ввода.</summary>
    public readonly List<MartialActionContext> History = new();

    /// <summary>Откаты принадлежат телу и сохраняются при смене школы.</summary>
    public readonly Dictionary<ProtoId<MartialMovePrototype>, TimeSpan> Cooldowns = new();
    public readonly Dictionary<string, TimeSpan> GroupCooldowns = new();
}

/// <summary>Хранит активное ожидание продолжения комбинации.</summary>
[RegisterComponent]
public sealed partial class MartialPendingComponent : Component
{
    /// <summary>Короткий приём, границы серии и время завершения ожидания.</summary>
    public PendingMartialMove Pending;
}

public readonly record struct PendingMartialMove(ProtoId<MartialMovePrototype> Move, int Start, int End, TimeSpan Deadline);
