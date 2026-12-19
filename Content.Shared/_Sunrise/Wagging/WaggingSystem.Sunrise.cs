using Content.Shared.Humanoid.Markings;
using Robust.Shared.Prototypes;

namespace Content.Shared.Wagging;

/// <summary>
/// Расширение системы виляния хвостом для предотвращения рассинхронизации состояния при смене маркировок.
/// </summary>
public sealed partial class WaggingSystem
{
    /// <summary>
    /// Вычисляет целевой идентификатор маркировки с учётом возможной рассинхронизации флага виляния.
    /// </summary>
    /// <param name="ent">Сущность с компонентом виляния.</param>
    /// <param name="currentMarkingId">Текущий идентификатор маркировки.</param>
    /// <param name="newMarkingId">Результирующий идентификатор маркировки.</param>
    /// <returns>Возвращает true, если удалось определить целевую маркировку.</returns>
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
            newMarkingId = currentMarkingId.Id.EndsWith(ent.Comp.Suffix)
                ? currentMarkingId
                : $"{currentMarkingId}{ent.Comp.Suffix}";
            return true;
        }

        if (currentMarkingId.Id.EndsWith(ent.Comp.Suffix))
        {
            newMarkingId = currentMarkingId.Id[..^ent.Comp.Suffix.Length];
            return true;
        }

        // Если хвост заменили в редакторе при включённом вилянии, фактическое состояние было статичным — включаем анимацию.
        ent.Comp.Wagging = true;
        DirtyField(ent, nameof(WaggingComponent.Wagging));
        newMarkingId = $"{currentMarkingId}{ent.Comp.Suffix}";
        return true;
    }
}
