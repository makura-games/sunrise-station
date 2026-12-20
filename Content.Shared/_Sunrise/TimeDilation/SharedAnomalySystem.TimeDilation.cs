using Content.Shared._Sunrise.TimeDilation;
using Content.Shared.Anomaly.Components;

namespace Content.Shared.Anomaly;

public abstract partial class SharedAnomalySystem
{
    [Dependency] private SharedTimeDilationSystem _timeDilation = default!;
    [Dependency] private EntityQuery<AnomalyPulsingComponent> _pulsingTimeQuery = default!;
    [Dependency] private EntityQuery<AnomalySupercriticalComponent> _supercriticalTimeQuery = default!;

    private void InitializeAnomalyTimeDilation() => UpdatesAfter.Add(typeof(SharedTimeDilationSystem));

    private float AdvanceAnomalyTime(EntityUid uid, AnomalyComponent anomaly, float frameTime)
    {
        var speed = _timeDilation.GetTimerSpeed(uid);
        if (speed == 1f)
            return frameTime;

        var delay = Timing.TickPeriod * (1f - speed);
        anomaly.NextPulseTime += delay;
        if (_net.IsServer)
            Dirty(uid, anomaly);

        if (_pulsingTimeQuery.TryComp(uid, out var pulse))
            pulse.EndTime += delay;

        if (_supercriticalTimeQuery.TryComp(uid, out var supercritical))
        {
            supercritical.EndTime += delay;
            if (_net.IsServer)
                Dirty(uid, supercritical);
        }

        return frameTime * speed;
    }
}
