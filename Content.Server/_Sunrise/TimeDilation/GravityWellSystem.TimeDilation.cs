using Content.Server.Singularity.Components;
using Content.Shared._Sunrise.TimeDilation;

namespace Content.Server.Singularity.EntitySystems;

public sealed partial class GravityWellSystem
{
    [Dependency] private SharedTimeDilationSystem _timeDilation = default!;

    private void InitializeGravityWellTimeDilation() => UpdatesAfter.Add(typeof(SharedTimeDilationSystem));

    private bool DelayGravityWell(EntityUid uid, GravityWellComponent well)
    {
        var speed = _timeDilation.GetTimerSpeed(uid);
        // LastPulseTime вычисляется из NextPulseTime. Сдвиг обоих исключает накопление силы при остановке.
        well.NextPulseTime += _timing.TickPeriod * (1f - speed);
        return speed == 0f;
    }
}
