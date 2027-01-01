using Content.Shared._Sunrise.TimeDilation;
using Content.Shared.Drowsiness;
using Content.Shared.StatusEffectNew;

namespace Content.Server.Drowsiness;

public sealed partial class DrowsinessSystem
{
    [Dependency] private SharedTimeDilationSystem _timeDilation = default!;

    private void InitializeTimeDilation()
    {
        UpdatesAfter.Add(typeof(SharedTimeDilationSystem));
        UpdatesAfter.Add(typeof(StatusEffectsSystem));
    }

    private void DelayDrowsinessIncident(DrowsinessStatusEffectComponent drowsiness, EntityUid target)
    {
        var tickPeriod = _timing.TickPeriod;
        if (drowsiness.NextIncidentTime > _timing.CurTime - tickPeriod)
            drowsiness.NextIncidentTime += tickPeriod * (1f - _timeDilation.GetTimerSpeed(target));
    }
}
