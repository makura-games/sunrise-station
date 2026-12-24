using Content.Shared.Body.Events;
using Content.Shared.Metabolism;
using Content.Shared.Mobs.Components;
using Robust.Shared.Containers;

namespace Content.Server._Sunrise.StasisPods;

/// <summary>
/// Замедляет жизнь тел, пока они лежат в <see cref="StasisPodComponent"/>.
/// </summary>
public sealed partial class StasisPodSystem : EntitySystem
{
    [Dependency] private MetabolizerSystem _metabolizer = default!;

    [Dependency] private EntityQuery<MobStateComponent> _mobQuery = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<StasisPodComponent, EntInsertedIntoContainerMessage>(OnInserted);
        SubscribeLocalEvent<StasisPodComponent, EntRemovedFromContainerMessage>(OnRemoved);
        SubscribeLocalEvent<InStasisPodComponent, GetMetabolicMultiplierEvent>(OnGetMultiplier);
    }

    private void OnInserted(Entity<StasisPodComponent> ent, ref EntInsertedIntoContainerMessage args)
    {
        if (!_mobQuery.HasComp(args.Entity))
            return;

        EnsureComp<InStasisPodComponent>(args.Entity).Multiplier = ent.Comp.Multiplier;
        _metabolizer.UpdateMetabolicMultiplier(args.Entity);
    }

    private void OnRemoved(Entity<StasisPodComponent> ent, ref EntRemovedFromContainerMessage args)
    {
        if (TerminatingOrDeleted(args.Entity) || !RemComp<InStasisPodComponent>(args.Entity))
            return;

        _metabolizer.UpdateMetabolicMultiplier(args.Entity);
    }

    private void OnGetMultiplier(Entity<InStasisPodComponent> ent, ref GetMetabolicMultiplierEvent args)
    {
        args.Multiplier *= ent.Comp.Multiplier;
    }
}
