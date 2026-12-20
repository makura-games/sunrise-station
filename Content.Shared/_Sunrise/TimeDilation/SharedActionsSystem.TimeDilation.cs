using Content.Shared._Sunrise.TimeDilation;
using Content.Shared.Actions.Components;

namespace Content.Shared.Actions;

public abstract partial class SharedActionsSystem
{
    private void InitializeTimeDilation()
    {
        SubscribeLocalEvent<ActionsComponent, TimeDilationTimerTickEvent>(OnTimeDilationTick);
    }

    private void OnTimeDilationTick(Entity<ActionsComponent> ent, ref TimeDilationTimerTickEvent args)
    {
        var tickPeriod = GameTiming.TickPeriod;
        var previousTick = GameTiming.CurTime - tickPeriod;
        var delay = tickPeriod * (1f - args.Speed);

        foreach (var uid in ent.Comp.Actions)
        {
            if (!_actionQuery.TryComp(uid, out var action) || action.AttachedEntity != ent.Owner ||
                action.Cooldown is not {} cooldown || cooldown.End <= previousTick || cooldown.End <= cooldown.Start)
                continue;

            // Сдвиг обеих границ сохраняет долю прошедшего времени для панели действий.
            SetCooldown((uid, action), cooldown.Start + delay, cooldown.End + delay);
        }
    }
}
