using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared.DragDrop;

namespace Content.Shared._Sunrise.ClockworkCult;

/// <summary>
/// Общая (Shared) логика drag-and-drop для установки перетаскиваемого циферблата в Сердце Ратвара.
/// </summary>
public sealed partial class SharedHeartOfRatvarSystem : EntitySystem
{
    [Dependency] private EntityQuery<ClockworkCultistComponent> _cultistQuery = default!;
    [Dependency] private EntityQuery<ClockworkPartComponent> _partQuery = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<ClockworkPartComponent, CanDragEvent>(OnPartCanDrag);
        SubscribeLocalEvent<HeartOfRatvarComponent, CanDropTargetEvent>(OnHeartCanDropTarget);
    }

    private void OnPartCanDrag(Entity<ClockworkPartComponent> ent, ref CanDragEvent args)
    {
        if (ent.Comp.PartType == ClockworkPartType.Dial)
            args.Handled = true;
    }

    private void OnHeartCanDropTarget(Entity<HeartOfRatvarComponent> ent, ref CanDropTargetEvent args)
    {
        if (args.Handled)
            return;

        if (!_cultistQuery.HasComponent(args.User))
            return;

        if (!_partQuery.TryGetComponent(args.Dragged, out var part))
            return;

        if (part.PartType != ClockworkPartType.Dial || !ent.Comp.CurseDial)
            return;

        args.CanDrop = true;
        args.Handled = true;
    }
}
