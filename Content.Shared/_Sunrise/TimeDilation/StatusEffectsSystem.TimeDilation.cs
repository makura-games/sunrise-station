using Content.Shared._Sunrise.TimeDilation;
using Content.Shared.StatusEffectNew.Components;
using Content.Shared.Weather;

namespace Content.Shared.StatusEffectNew;

public sealed partial class StatusEffectsSystem
{
    private void InitializeTimeDilation()
    {
        UpdatesAfter.Add(typeof(SharedTimeDilationSystem));
        SubscribeLocalEvent<StatusEffectContainerComponent, TimeDilationTimerTickEvent>(OnTimeDilationTick);
    }

    private void OnTimeDilationTick(Entity<StatusEffectContainerComponent> ent, ref TimeDilationTimerTickEvent args)
    {
        if (ent.Comp.ActiveStatusEffects is not {} container)
            return;

        var tickPeriod = _timing.TickPeriod;
        var previousTick = _timing.CurTime - tickPeriod;
        var delay = tickPeriod * (1f - args.Speed);

        foreach (var uid in container.ContainedEntities)
        {
            if (!_effectQuery.TryComp(uid, out var effect) || effect.AppliedTo != ent.Owner ||
                HasComp<WeatherStatusEffectComponent>(uid))
                continue;

            if (effect.EndEffectTime is {} endTime && endTime > previousTick)
            {
                SetStatusEffectStartTime((uid, effect), effect.StartEffectTime + delay);
                SetStatusEffectEndTime((uid, effect), endTime + delay);
            }
            else if (effect.EndEffectTime == null && !effect.Applied && effect.StartEffectTime > previousTick)
            {
                SetStatusEffectStartTime((uid, effect), effect.StartEffectTime + delay);
            }
        }
    }
}
