using Content.Shared._Sunrise.TimeDilation;
using Content.Shared.Weapons.Ranged.Components;

namespace Content.Shared.Weapons.Ranged.Systems;

public sealed partial class RechargeBasicEntityAmmoSystem
{
    private void InitializeTimeDilation()
    {
        UpdatesAfter.Add(typeof(SharedTimeDilationSystem));
        SubscribeLocalEvent<RechargeBasicEntityAmmoComponent, TimeDilationTimerTickEvent>(OnTimeDilationTick);
    }

    private void OnTimeDilationTick(Entity<RechargeBasicEntityAmmoComponent> ent, ref TimeDilationTimerTickEvent args)
    {
        var tickPeriod = _timing.TickPeriod;
        if (ent.Comp.NextCharge is not {} nextCharge || nextCharge <= _timing.CurTime - tickPeriod)
            return;

        ent.Comp.NextCharge = nextCharge + tickPeriod * (1f - args.Speed);
        Dirty(ent);
    }
}
