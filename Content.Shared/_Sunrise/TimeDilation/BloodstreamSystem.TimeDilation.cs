using Content.Shared._Sunrise.TimeDilation;
using Content.Shared.Body.Components;

// ReSharper disable once CheckNamespace
namespace Content.Shared.Body.Systems;

public sealed partial class BloodstreamSystem
{
    public override void Initialize()
    {
        base.Initialize();
        UpdatesAfter.Add(typeof(SharedTimeDilationSystem));
        SubscribeLocalEvent<BloodstreamComponent, TimeDilationTimerTickEvent>(OnBloodstreamTimeTick);
    }

    private void OnBloodstreamTimeTick(Entity<BloodstreamComponent> ent, ref TimeDilationTimerTickEvent args)
    {
        ent.Comp.NextUpdate += _timing.TickPeriod * (1f - args.Speed);
        DirtyField(ent.Owner, ent.Comp, nameof(BloodstreamComponent.NextUpdate));
    }
}
