using Content.Shared._Sunrise.TimeDilation;
using Content.Shared.Damage.Components;

// ReSharper disable once CheckNamespace
namespace Content.Shared.Damage.Systems;

public abstract partial class SharedStaminaSystem
{
    [Dependency] private SharedTimeDilationSystem _timeDilation = default!;

    private void InitializeStaminaTimeDilation()
    {
        UpdatesAfter.Add(typeof(SharedTimeDilationSystem));
    }

    private bool DelayStaminaRecovery(EntityUid uid, StaminaComponent component)
    {
        var speed = _timeDilation.GetTimerSpeed(uid);
        if (speed == 1f)
            return false;

        component.NextUpdate += Timing.TickPeriod * (1f - speed);
        Dirty(uid, component);
        return speed == 0f;
    }
}
