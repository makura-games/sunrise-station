using Content.Server._Sunrise.Options;

namespace Content.Server.Entry;

public sealed partial class EntryPoint
{
    public override void Shutdown()
    {
        // Движок останавливает системы ECS после Dispose, когда БД уже может быть закрыта.
        if (_entSys.TryGetEntitySystem<SettingsMetricsSystem>(out var metrics))
            metrics.FlushPendingSettings();

        base.Shutdown();
    }
}
