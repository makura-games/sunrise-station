using Content.Shared._Sunrise.TimeDilation;
using Content.Shared.Damage.Components;

// ReSharper disable once CheckNamespace
namespace Content.Shared.Damage.Systems;

public sealed partial class PassiveDamageSystem
{
    [Dependency] private SharedTimeDilationSystem _timeDilation = default!;

    public override void Initialize()
    {
        base.Initialize();
        UpdatesAfter.Add(typeof(SharedTimeDilationSystem));
    }

    private bool DelayPassiveDamage(EntityUid uid, PassiveDamageComponent component)
    {
        var speed = _timeDilation.GetTimerSpeed(uid);
        if (speed == 1f)
            return false;

        component.NextDamage += _timing.TickPeriod * (1f - speed);
        Dirty(uid, component);
        return speed == 0f;
    }
}
