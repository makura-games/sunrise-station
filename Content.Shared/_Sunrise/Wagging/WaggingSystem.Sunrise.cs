using Content.Shared.Humanoid.Markings;
using Robust.Shared.Utility;

namespace Content.Shared.Wagging;

/// <summary>
/// Расширение системы виляния хвостом для корректного переключения и синхронизации состояния маркировок.
/// </summary>
public sealed partial class WaggingSystem
{
    /// <summary>
    /// Переключает состояние виляния хвостом с учётом фактического состояния надетых маркировок.
    /// </summary>
    /// <param name="ent">Сущность с компонентом виляния.</param>
    /// <param name="desired">Целевое состояние виляния или null для инверсии.</param>
    /// <returns>Возвращает true, если состояние виляния было успешно изменено.</returns>
    private bool TryToggleSunriseWagging(Entity<WaggingComponent?> ent, bool? desired)
    {
        if (!Resolve(ent, ref ent.Comp))
            return false;

        if (!_visualBody.TryGatherMarkingsData(ent.Owner,
                [ent.Comp.Layer],
                out _,
                out _,
                out var applied))
        {
            return false;
        }

        if (!applied.TryGetValue(ent.Comp.Organ, out var markingsSet))
            return false;

        var isCurrentlyWagging = false;
        foreach (var (_, layerMarkings) in markingsSet)
        {
            foreach (var marking in layerMarkings)
            {
                if (marking.MarkingId.Id.EndsWith(ent.Comp.Suffix))
                {
                    isCurrentlyWagging = true;
                    break;
                }
            }

            if (isCurrentlyWagging)
                break;
        }

        var targetWagging = desired ?? !isCurrentlyWagging;
        if (targetWagging == isCurrentlyWagging && ent.Comp.Wagging == targetWagging)
            return false;

        var anyChanged = false;
        markingsSet = markingsSet.ShallowClone();
        foreach (var (layers, _) in markingsSet)
        {
            markingsSet[layers] = markingsSet[layers].ShallowClone();
            var layerMarkings = markingsSet[layers];

            for (var i = 0; i < layerMarkings.Count; i++)
            {
                var currentMarkingId = layerMarkings[i].MarkingId;
                string newMarkingId;

                if (targetWagging)
                {
                    newMarkingId = currentMarkingId.Id.EndsWith(ent.Comp.Suffix)
                        ? currentMarkingId
                        : $"{currentMarkingId}{ent.Comp.Suffix}";
                }
                else
                {
                    newMarkingId = currentMarkingId.Id.EndsWith(ent.Comp.Suffix)
                        ? currentMarkingId.Id[..^ent.Comp.Suffix.Length]
                        : currentMarkingId;
                }

                if (newMarkingId == currentMarkingId.Id)
                    continue;

                if (!ProtoMan.HasIndex<MarkingPrototype>(newMarkingId))
                    continue;

                layerMarkings[i] = layerMarkings[i].DeepClone() with { MarkingId = newMarkingId };
                anyChanged = true;
            }
        }

        if (!anyChanged)
        {
            if (ent.Comp.Wagging)
            {
                ent.Comp.Wagging = false;
                DirtyField(ent, nameof(WaggingComponent.Wagging));
            }

            return false;
        }

        ent.Comp.Wagging = targetWagging;
        DirtyField(ent, nameof(WaggingComponent.Wagging));

        _visualBody.ApplyMarkings(ent, new()
        {
            [ent.Comp.Organ] = markingsSet
        });

        return true;
    }
}
