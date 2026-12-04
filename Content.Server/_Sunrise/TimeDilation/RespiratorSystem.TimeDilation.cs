using Content.Server.Body.Components;
using Content.Shared._Sunrise.TimeDilation;

// ReSharper disable once CheckNamespace
namespace Content.Server.Body.Systems;

public sealed partial class RespiratorSystem
{
    [Dependency] private SharedTimeDilationSystem _timeDilation = default!;

    private void InitializeRespirationTimeDilation()
    {
        UpdatesAfter.Add(typeof(SharedTimeDilationSystem));
    }

    private bool DelayRespiration(EntityUid uid, RespiratorComponent respirator)
    {
        var speed = _timeDilation.GetTimerSpeed(uid);
        if (speed == 1f)
            return false;

        respirator.NextUpdate += _gameTiming.TickPeriod * (1f - speed);
        return speed == 0f;
    }
}
