using Content.Server.Administration.Managers;
using Content.Server.GameTicking;
using Content.Server.Ghost.Roles;
using Content.Server.Station.Systems;
using Content.Server._Sunrise.Storyteller.Components;
using Content.Shared.AlertLevel;
using Content.Shared.Cargo;
using Content.Shared.Damage.Systems;
using Content.Shared.GameTicking;
using Content.Shared.Materials;
using Content.Shared.Mind;
using Content.Shared.Mobs.Components;
using Content.Shared.Power.EntitySystems;
using Content.Shared.Roles;
using Content.Shared.Roles.Jobs;
using Content.Shared.Tag;
using Content.Shared.Vehicle.Systems;
using Content.Shared._Sunrise.SunriseCCVars;
using Robust.Server.Player;
using Robust.Shared.Configuration;
using Robust.Shared.Containers;
using Robust.Shared.Enums;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._Sunrise.StationMetrics;

/// <summary>
/// Периодически собирает метрики основной станции и рассылает <see cref="StationMetricsUpdatedEvent"/>.
/// Не зависит от Рассказчика и работает в любом игровом режиме.
/// </summary>
public sealed partial class StationMetricsSystem : EntitySystem
{
    /*
     * Жизненный цикл, расписание расчётов, сглаживание и публичный API.
     */

    [Dependency] private IPlayerManager _playerManager = default!;
    [Dependency] private IAdminManager _adminManager = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IComponentFactory _componentFactory = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private GameTicker _gameTicker = default!;
    [Dependency] private AlertLevelSystem _alertLevel = default!;
    [Dependency] private DamageableSystem _damageableSystem = default!;
    [Dependency] private GhostRoleSystem _ghostRoleSystem = default!;
    [Dependency] private SharedBatterySystem _batterySystem = default!;
    [Dependency] private SharedCargoSystem _cargoSystem = default!;
    [Dependency] private SharedContainerSystem _containerSystem = default!;
    [Dependency] private SharedJobSystem _jobSystem = default!;
    [Dependency] private SharedMaterialStorageSystem _materialStorage = default!;
    [Dependency] private SharedMindSystem _mindSystem = default!;
    [Dependency] private SharedRoleSystem _roleSystem = default!;
    [Dependency] private SharedTransformSystem _transformSystem = default!;
    [Dependency] private StationSystem _stationSystem = default!;
    [Dependency] private TagSystem _tagSystem = default!;
    [Dependency] private VehicleSystem _vehicleSystem = default!;
    [Dependency] private EntityQuery<TransformComponent> _xformQuery = default!;
    [Dependency] private EntityQuery<MobStateComponent> _mobStateQuery = default!;
    [Dependency] private EntityQuery<MainStationComponent> _mainStationQuery = default!;

    private static readonly TimeSpan RoundStartDelay = TimeSpan.FromSeconds(5);
    private const float MinUpdateIntervalSeconds = 1f;

    private readonly List<TimeSpan> _joinTimestamps = new();
    private readonly List<TimeSpan> _leaveTimestamps = new();
    private readonly Dictionary<EntityUid, int> _cargoSpent = new();

    private StationMetricsSnapshot? _latest;
    private SmoothingState _smoothing;
    private TimeSpan _nextUpdate;
    private TimeSpan _roundStartTime;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();

        InitializeTelemetry();

        _playerManager.PlayerStatusChanged += OnPlayerStatusChanged;
        SubscribeLocalEvent<PlayerJoinedLobbyEvent>(OnPlayerJoinedLobby);
        SubscribeLocalEvent<GameRunLevelChangedEvent>(OnRunLevelChanged);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnRoundRestartCleanup);
        SubscribeLocalEvent<SunriseAlertLevelChangedEvent>(OnAlertLevelChanged);
        SubscribeLocalEvent<CargoFundsSpentEvent>(OnCargoFundsSpent);
        SubscribeLocalEvent<CheckAntagLoudEvent>(OnCheckSiliconAntagLoud);
    }

    /// <inheritdoc/>
    public override void Shutdown()
    {
        base.Shutdown();
        _playerManager.PlayerStatusChanged -= OnPlayerStatusChanged;
    }

    private void OnRunLevelChanged(GameRunLevelChangedEvent ev)
    {
        if (ev.New != GameRunLevel.InRound)
            return;

        // Замеры до старта раунда сделаны на пустой станции и исказили бы сглаживание.
        _latest = null;
        _smoothing = default;
        _roundStartTime = _timing.CurTime;
        _nextUpdate = _timing.CurTime + RoundStartDelay;
        RecordInitialAlertLevels();
    }

    private void OnRoundRestartCleanup(RoundRestartCleanupEvent ev)
    {
        _joinTimestamps.Clear();
        _leaveTimestamps.Clear();
        _cargoSpent.Clear();
        _alertLevelHistory.Clear();
        _latest = null;
        _smoothing = default;
        _roundStartTime = _timing.CurTime;
    }

    private void OnPlayerJoinedLobby(PlayerJoinedLobbyEvent ev)
    {
        _joinTimestamps.Add(_timing.CurTime);
    }

    private void OnPlayerStatusChanged(object? sender, SessionStatusEventArgs e)
    {
        if (e.NewStatus == SessionStatus.Disconnected)
            _leaveTimestamps.Add(_timing.CurTime);
    }

    private void OnCargoFundsSpent(ref CargoFundsSpentEvent ev)
    {
        if (ev.Cost > 0 && _mainStationQuery.HasComp(ev.Station))
            _cargoSpent[ev.Station] = _cargoSpent.GetValueOrDefault(ev.Station) + ev.Cost;
    }

    /// <summary>
    /// Возвращает последний плановый снимок. Если его ещё нет, выполняет расчёт немедленно.
    /// </summary>
    public StationMetricsSnapshot GetLatestMetrics()
    {
        return _latest ?? UpdateMetrics();
    }

    /// <summary>
    /// Возвращает последний снимок для основной станции раунда.
    /// </summary>
    /// <returns><see langword="false"/>, если станция не является основной и метрики по ней не собираются.</returns>
    public bool TryGetMetricsForStation(EntityUid station, out StationMetricsSnapshot metrics)
    {
        if (!_mainStationQuery.HasComp(station))
        {
            metrics = default;
            return false;
        }

        metrics = GetLatestMetrics();
        return true;
    }

    /// <summary>
    /// Считает метрики на текущий момент, не сдвигая сглаживание и не публикуя результат.
    /// </summary>
    public StationMetricsSnapshot ComputeSnapshot()
    {
        return ComputeSnapshot(out _);
    }

    /// <summary>
    /// Выполняет полный расчёт: сохраняет снимок и сглаживание, обновляет телеметрию и рассылает событие.
    /// </summary>
    public StationMetricsSnapshot UpdateMetrics()
    {
        var snapshot = ComputeSnapshot(out _smoothing);
        _latest = snapshot;

        UpdatePrometheusGauges(snapshot);
        LogTelemetry(snapshot);

        // Подписчики могут менять состав станций, поэтому список фиксируется до рассылки.
        var stations = new List<EntityUid>();
        var query = EntityQueryEnumerator<MainStationComponent>();
        while (query.MoveNext(out var station, out _))
        {
            stations.Add(station);
        }

        foreach (var station in stations)
        {
            var ev = new StationMetricsUpdatedEvent(station, snapshot);
            RaiseLocalEvent(station, ref ev, true);
        }

        return snapshot;
    }

    /// <inheritdoc/>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        if (_gameTicker.RunLevel != GameRunLevel.InRound || _timing.CurTime < _nextUpdate)
            return;

        var interval = _cfg.GetCVar(SunriseCCVars.StationMetricsUpdateInterval);
        if (interval <= 0f)
            interval = _cfg.GetCVar(SunriseCCVars.StorytellerCheckInterval);

        _nextUpdate = _timing.CurTime + TimeSpan.FromSeconds(MathF.Max(MinUpdateIntervalSeconds, interval));
        UpdateMetrics();
    }

    private StationMetricsSnapshot ComputeSnapshot(out SmoothingState smoothing)
    {
        var metrics = CollectRawMetrics(out var armedStationCrewScore);
        var alpha = _cfg.GetCVar(SunriseCCVars.StationMetricsEmaAlpha);
        var decay = _cfg.GetCVar(SunriseCCVars.StationMetricsMaterialDecay);

        smoothing = new SmoothingState
        {
            ArmedCrew = StationMetricsFormulas.Ema(_smoothing.ArmedCrew, armedStationCrewScore, alpha),
            Mechs = StationMetricsFormulas.Ema(_smoothing.Mechs, metrics.MechCombatScore, alpha),
            Silicons = StationMetricsFormulas.Ema(_smoothing.Silicons, metrics.SiliconCombatScore, alpha),
            Technology = MathF.Max(_smoothing.Technology, metrics.ResearchStorytellerScore),
            Materials = StationMetricsFormulas.DecayingMax(_smoothing.Materials, metrics.MaterialStrengthScore, decay),
        };

        metrics.Decision.ArmedCrewScore = smoothing.ArmedCrew ?? 0f;
        metrics.Decision.MechScore = smoothing.Mechs ?? 0f;
        metrics.Decision.SiliconScore = smoothing.Silicons ?? 0f;
        metrics.Decision.TechnologyScore = smoothing.Technology;
        metrics.Decision.MaterialScore = smoothing.Materials;

        StationMetricsFormulas.ApplyCrewStress(ref metrics);
        StationMetricsFormulas.ApplyStationStrength(ref metrics, StationStrengthScales.Default);
        return metrics;
    }

    /// <summary>
    /// Память сглаживания между плановыми расчётами, сбрасывается каждый раунд.
    /// </summary>
    private struct SmoothingState
    {
        public float? ArmedCrew;
        public float? Mechs;
        public float? Silicons;
        public float Technology;
        public float Materials;
    }
}
