using Content.Shared._Sunrise.TimeDilation;
using Content.Shared.Body.Components;

// ReSharper disable once CheckNamespace
namespace Content.Shared.Body.Systems;

public sealed partial class BloodstreamSystem
{
    [Dependency] private SharedTimeDilationSystem _timeDilation = default!;

    public override void Initialize()
    {
        base.Initialize();
        UpdatesAfter.Add(typeof(SharedTimeDilationSystem));
    }

    private bool DelayBloodstreamUpdate(EntityUid uid, BloodstreamComponent bloodstream)
    {
        var speed = _timeDilation.GetTimerSpeed(uid);
        if (speed == 1f)
            return false;

        bloodstream.NextUpdate += _timing.TickPeriod * (1f - speed);
        DirtyField(uid, bloodstream, nameof(BloodstreamComponent.NextUpdate));
        return speed == 0f;
    }
}
