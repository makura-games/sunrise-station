using Content.Shared.Humanoid.Markings;
using Robust.Shared.Prototypes;

namespace Content.Shared.Wagging;

/// <summary>
/// Расширение системы виляния хвостом для корректного переключения идентификаторов маркировок.
/// </summary>
public sealed partial class WaggingSystem
{
    /// <summary>
    /// Вычисляет целевой идентификатор маркировки при переключении виляния хвостом без мутации состояния компонента.
    /// </summary>
    /// <param name="ent">Сущность с компонентом виляния.</param>
    /// <param name="currentMarkingId">Текущий идентификатор маркировки.</param>
    /// <param name="newMarkingId">Результирующий идентификатор маркировки.</param>
    /// <returns>Возвращает true, если требуется обновить идентификатор маркировки.</returns>
    private bool TryResolveWaggingMarkingId(
        Entity<WaggingComponent?> ent,
        ProtoId<MarkingPrototype> currentMarkingId,
        out string newMarkingId)
    {
        newMarkingId = currentMarkingId;

        if (!Resolve(ent, ref ent.Comp))
            return false;

        if (ent.Comp.Wagging)
        {
            if (currentMarkingId.Id.EndsWith(ent.Comp.Suffix))
                return false;

            newMarkingId = $"{currentMarkingId}{ent.Comp.Suffix}";
            return true;
        }

        if (!currentMarkingId.Id.EndsWith(ent.Comp.Suffix))
            return false;

        newMarkingId = currentMarkingId.Id[..^ent.Comp.Suffix.Length];
        return true;
    }
}
