using Content.Shared._Sunrise.TimeDilation;
using Content.Shared.Atmos.Components;

namespace Content.Server.Atmos.EntitySystems;

public sealed partial class FlammableSystem
{
    private void InitializeTimeDilation()
    {
        UpdatesAfter.Add(typeof(SharedTimeDilationSystem));
        SubscribeLocalEvent<FlammableComponent, TimeDilationTimerTickEvent>(OnTimeDilationTick);
    }

    private void OnTimeDilationTick(Entity<FlammableComponent> ent, ref TimeDilationTimerTickEvent args)
    {
        var tickPeriod = _timing.TickPeriod;
        var previousTick = _timing.CurTime - tickPeriod;
        var delay = tickPeriod * (1f - args.Speed);

        if ((ent.Comp.OnFire || ent.Comp.FireStacks < 0) && ent.Comp.NextUpdate > previousTick)
            ent.Comp.NextUpdate += delay;

        if (ent.Comp.ResistCompleteTime > previousTick)
            ent.Comp.ResistCompleteTime += delay;
    }
}
