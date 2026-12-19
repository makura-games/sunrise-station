using Content.Server._Sunrise.Options;

namespace Content.Server.Entry;

public sealed partial class EntryPoint
{
    private bool _databaseStarted;

    private void FlushSunriseSettings()
    {
        if (_entSys.TryGetEntitySystem<SettingsMetricsSystem>(out var metrics))
            metrics.FlushPendingSettings();
    }
}
