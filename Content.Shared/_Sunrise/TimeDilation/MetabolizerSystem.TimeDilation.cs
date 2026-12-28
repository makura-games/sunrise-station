using Content.Shared._Sunrise.TimeDilation;

namespace Content.Shared.Metabolism;

public sealed partial class MetabolizerSystem
{
    [Dependency] private SharedTimeDilationSystem _timeDilation = default!;

    public override void Initialize()
    {
        base.Initialize();
        UpdatesAfter.Add(typeof(SharedTimeDilationSystem));
    }

    private bool DelayMetabolism(EntityUid uid, MetabolizerComponent metabolizer)
    {
        var owner = _organQuery.TryComp(uid, out var organ) && organ.Body is { } body ? body : uid;
        var speed = _timeDilation.GetTimerSpeed(owner);
        if (speed == 1f)
            return false;

        metabolizer.NextUpdate += _gameTiming.TickPeriod * (1f - speed);
        Dirty(uid, metabolizer);
        return speed == 0f;
    }
}
