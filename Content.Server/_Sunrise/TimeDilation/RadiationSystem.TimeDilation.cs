using Content.Shared._Sunrise.TimeDilation;

namespace Content.Server.Radiation.Systems;

public sealed partial class RadiationSystem
{
    [Dependency] private SharedTimeDilationSystem _timeDilation = default!;

    private void InitializeRadiationTimeDilation() => UpdatesAfter.Add(typeof(SharedTimeDilationSystem));

    private float DilateRadiationSource(EntityUid source, float intensity) =>
        intensity * _timeDilation.GetTimerSpeed(source);
}
