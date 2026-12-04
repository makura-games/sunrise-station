using Content.Shared._Sunrise.TimeDilation;
using Content.Shared.Timing.Components;
using Content.Shared.Weapons.Ranged.Components;

namespace Content.Shared.Timing.Systems;

public sealed partial class UseDelaySystem
{
    [SubscribeLocalEvent]
    private void OnGunUseDelayTimeDilationTick(
        Entity<UseDelayOnShootComponent> ent,
        ref TimeDilationTimerTickEvent args)
    {
        var tickPeriod = _gameTiming.TickPeriod;
        if (!TryComp<UseDelayComponent>(ent, out var useDelay) ||
            !useDelay.Delays.TryGetValue(DefaultId, out var entry) ||
            entry.EndTime <= _gameTiming.CurTime - tickPeriod || entry.EndTime <= entry.StartTime)
            return;

        var delay = tickPeriod * (1f - args.Speed);
        entry.StartTime += delay;
        entry.EndTime += delay;
        Dirty(ent.Owner, useDelay);
    }
}
