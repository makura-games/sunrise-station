using Content.Shared.Atmos.Components;
using Prometheus;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Timing;

namespace Content.Server._Sunrise.PrometheusMetrics;

/// <summary>
/// Раз в несколько секунд публикует объём работы физики и атмосферы.
/// По этим числам видно, из-за чего тик дорожает к концу раунда.
/// </summary>
public sealed partial class ServerLoadMetricsSystem : EntitySystem
{
    private static readonly TimeSpan UpdateInterval = TimeSpan.FromSeconds(5);

    private static readonly Gauge AwakeBodies = Metrics.CreateGauge(
        "physics_awake_body_count",
        "Число неспящих физических тел, для которых симуляция не приостановлена.");

    private static readonly Gauge AwakeBodyContacts = Metrics.CreateGauge(
        "physics_awake_body_contact_count",
        "Сумма контактов неспящих тел, включая тела на паузе. Контакт двух неспящих тел учитывается дважды.");

    private static readonly Gauge ActiveTiles = Metrics.CreateGauge(
        "atmos_active_tile_count",
        "Число активных тайлов атмосферы на работающих гридах.");

    private static readonly Gauge HotspotTiles = Metrics.CreateGauge(
        "atmos_hotspot_tile_count",
        "Число горящих тайлов атмосферы на работающих гридах.");

    private static readonly Gauge ExcitedGroups = Metrics.CreateGauge(
        "atmos_excited_group_count",
        "Число групп активных тайлов атмосферы на работающих гридах.");

    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;

    private TimeSpan _nextUpdate;

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        // Реальное время: замеры не должны останавливаться вместе с игровой паузой.
        if (_timing.RealTime < _nextUpdate)
            return;

        _nextUpdate = _timing.RealTime + UpdateInterval;

        var load = GetLoad();
        AwakeBodies.Set(load.AwakeBodies);
        AwakeBodyContacts.Set(load.AwakeBodyContacts);
        ActiveTiles.Set(load.ActiveTiles);
        HotspotTiles.Set(load.HotspotTiles);
        ExcitedGroups.Set(load.ExcitedGroups);
    }

    /// <summary>
    /// Считает текущий объём работы физики и атмосферы.
    /// </summary>
    public ServerLoad GetLoad()
    {
        var awakeBodies = 0;
        var contacts = 0;
        foreach (var body in _physics.AwakeBodies)
        {
            // CollideContacts проверяет контакты и на паузе. Ограничение по паузе применяется позже, в Step.
            contacts += body.Comp1.ContactCount;

            if (Paused(body.Owner) && !body.Comp1.IgnorePaused)
                continue;

            awakeBodies++;
        }

        var activeTiles = 0;
        var hotspotTiles = 0;
        var excitedGroups = 0;
        // Гриды на паузе пропускаются: атмосфера их не обрабатывает, значит, и нагрузки от них нет.
        var query = EntityQueryEnumerator<GridAtmosphereComponent>();
        while (query.MoveNext(out var atmosphere))
        {
            activeTiles += atmosphere.ActiveTilesCount;
            hotspotTiles += atmosphere.HotspotTilesCount;
            excitedGroups += atmosphere.ExcitedGroupCount;
        }

        return new ServerLoad(awakeBodies, contacts, activeTiles, hotspotTiles, excitedGroups);
    }
}

/// <summary>
/// Объём работы физики и атмосферы на момент замера.
/// </summary>
public readonly record struct ServerLoad(
    int AwakeBodies,
    int AwakeBodyContacts,
    int ActiveTiles,
    int HotspotTiles,
    int ExcitedGroups);
