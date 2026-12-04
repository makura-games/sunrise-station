using Content.Shared._Sunrise.TimeDilation;

namespace Content.Shared.StatusEffect;

public sealed partial class StatusEffectsSystem
{
    private void InitializeTimeDilation()
    {
        UpdatesAfter.Add(typeof(SharedTimeDilationSystem));
        SubscribeLocalEvent<StatusEffectsComponent, TimeDilationTimerTickEvent>(OnTimeDilationTick);
    }

    private void OnTimeDilationTick(Entity<StatusEffectsComponent> ent, ref TimeDilationTimerTickEvent args)
    {
        var tickPeriod = _gameTiming.TickPeriod;
        var previousTick = _gameTiming.CurTime - tickPeriod;
        var delay = tickPeriod * (1f - args.Speed);
        var changed = false;

        foreach (var (key, state) in ent.Comp.ActiveEffects)
        {
            var (startTime, endTime) = state.Cooldown;
            if (endTime < previousTick || endTime <= startTime)
                continue;

            state.Cooldown = (startTime + delay, endTime + delay);
            changed = true;

            if (ProtoMan.TryIndex<StatusEffectPrototype>(key, out var proto) && proto.Alert is {} alert)
                _alertsSystem.ShowAlert(ent.Owner, alert, null, GetAlertCooldown(ent, alert, ent.Comp));
        }

        if (changed)
            Dirty(ent);
    }
}
