using Content.Server._Sunrise.Objectives.Components;
using Content.Server.Objectives.Components;
using Content.Server.Objectives.Systems;
using Content.Shared.Objectives.Components;
using Content.Shared.Research.Prototypes;
using Robust.Shared.Prototypes;

namespace Content.Server._Sunrise.Objectives.Systems;

/// <summary>
/// Рассчитывает прогресс цели на кражу исследовательских данных.
/// </summary>
public sealed partial class StealResearchDataConditionSystem : EntitySystem
{
    [Dependency] private NumberObjectiveSystem _number = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<StealResearchDataConditionComponent, ObjectiveGetProgressEvent>(OnGetProgress);
    }

    private void OnGetProgress(Entity<StealResearchDataConditionComponent> ent, ref ObjectiveGetProgressEvent args)
    {
        var target = _number.GetTarget(ent.Owner);
        args.Progress = target == 0
            ? 1f
            : MathF.Min(ent.Comp.DownloadedTechnologies.Count / (float) target, 1f);
    }

    /// <summary>
    /// Возвращает уже скачанные технологии и требуемое количество для незавершённой цели.
    /// </summary>
    public bool TryGetPendingDownloads(
        EntityUid objective,
        out IReadOnlySet<ProtoId<TechnologyPrototype>> downloaded,
        out int target)
    {
        downloaded = default!;
        target = 0;
        if (!TryComp<StealResearchDataConditionComponent>(objective, out var condition) ||
            !TryComp<NumberObjectiveComponent>(objective, out var number))
            return false;

        target = _number.GetTarget(objective, number);
        downloaded = condition.DownloadedTechnologies;
        return target > 0 && downloaded.Count < target;
    }

    /// <summary>
    /// Засчитывает уникальную технологию цели и возвращает текущий прогресс.
    /// </summary>
    public bool TryRecordDownload(EntityUid objective, ProtoId<TechnologyPrototype> technology, out int count, out int target)
    {
        count = 0;
        if (!TryGetPendingDownloads(objective, out _, out target) ||
            !TryComp<StealResearchDataConditionComponent>(objective, out var condition) ||
            !condition.DownloadedTechnologies.Add(technology))
        {
            return false;
        }

        count = condition.DownloadedTechnologies.Count;
        return true;
    }
}
