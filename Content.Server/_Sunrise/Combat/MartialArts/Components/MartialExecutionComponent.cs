using Content.Shared._Sunrise.Combat.MartialArts.Prototypes;
using Robust.Shared.Prototypes;

namespace Content.Server._Sunrise.Combat.MartialArts.Components;

/// <summary>Журнал исполнений на теле, сохраняемый при смене школы для защиты от повторного списания.</summary>
[RegisterComponent]
public sealed partial class MartialExecutionComponent : Component
{
    /// <summary>Последние результаты; исполнение заносится до первого изменения мира.</summary>
    public readonly Dictionary<MartialExecutionKey, MartialExecutionResult> Results = new();
    /// <summary>Номера не выше этой границы больше не принимаются даже после очистки журнала.</summary>
    public long RetiredActionId = long.MinValue;
    /// <summary>Статусы, созданные исполнителем, для отзыва вместе со знанием.</summary>
    public readonly HashSet<EntityUid> Statuses = new();
}

/// <summary>Один выбранный приём одного подтверждённого действия.</summary>
public readonly record struct MartialExecutionKey(long ActionId, ProtoId<MartialMovePrototype> Move);

/// <summary>Partial означает, что выполненная часть и стоимость больше не повторяются.</summary>
public enum MartialExecutionResult : byte { Rejected, InProgress, Completed, Partial }

/// <summary>Источник статуса; запрещает удаление или обновление чужого эффекта.</summary>
[RegisterComponent]
public sealed partial class MartialStatusSourceComponent : Component
{
    /// <summary>Исполнитель, создавший статус.</summary>
    public EntityUid User;
    /// <summary>Школа, которой принадлежит статус.</summary>
    public ProtoId<MartialArtPrototype> Style;
    /// <summary>Сон начался этой операцией; после удаления статуса можно попытаться пробудить участника.</summary>
    public bool WakeOnRemoval;
}
