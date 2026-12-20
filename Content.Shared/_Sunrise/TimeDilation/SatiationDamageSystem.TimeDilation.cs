using Content.Shared._Sunrise.TimeDilation;
using Content.Shared.Nutrition.Components;

// ReSharper disable once CheckNamespace
namespace Content.Shared.Nutrition.EntitySystems;

public sealed partial class SatiationDamageSystem
{
    [Dependency] private SharedTimeDilationSystem _timeDilation = default!;

    public override void Initialize()
    {
        base.Initialize();
        UpdatesAfter.Add(typeof(SharedTimeDilationSystem));
        UpdatesAfter.Add(typeof(SatiationSystem));
    }

    private bool DelaySatiationDamage(EntityUid uid, SatiationDamageComponent component)
    {
        var speed = _timeDilation.GetTimerSpeed(uid);
        if (speed == 1f)
            return false;

        component.NextDamageTime += _timing.TickPeriod * (1f - speed);
        DirtyField(uid, component, nameof(SatiationDamageComponent.NextDamageTime));
        return speed == 0f;
    }
}
