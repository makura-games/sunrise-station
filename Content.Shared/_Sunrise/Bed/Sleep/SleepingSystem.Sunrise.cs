using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;

// ReSharper disable once CheckNamespace
namespace Content.Shared.Bed.Sleep;

public sealed partial class SleepingSystem
{
    /// <summary>Проверяет возможность принудительного сна до списания стоимости боевого приёма.</summary>
    public bool CanForceSleeping(Entity<MobStateComponent?> ent)
    {
        if (!Resolve(ent, ref ent.Comp, false) || ent.Comp.CurrentState == MobState.Dead)
            return false;

        var attempt = new TryingToSleepEvent(ent);
        RaiseLocalEvent(ent, ref attempt);
        return !attempt.Cancelled;
    }
}
