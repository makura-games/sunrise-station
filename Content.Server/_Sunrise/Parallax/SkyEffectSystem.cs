using Content.Server._Sunrise.BloodCult;
using Content.Server._Sunrise.BloodCult.GameRule;
using Content.Server.Solar.EntitySystems;
using Content.Server.Station.Systems;
using Content.Server.Tesla.Components;
using Content.Shared._Sunrise.Parallax;
using Content.Shared._Sunrise.SunriseCCVars;
using Content.Shared.GameTicking;
using Content.Shared.GameTicking.Components;
using Content.Shared.Shuttles.Components;
using Content.Shared.Singularity.Components;
using Robust.Shared.Configuration;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._Sunrise.Parallax;

/// <summary>
/// Серверная часть эффектов неба: связывает события раунда с прототипами <see cref="SkyEffectPrototype"/>,
/// следит за угрозами, видимыми с неба, и разыгрывает редкие небесные события раунда.
/// </summary>
public sealed partial class SkyEffectSystem : SharedSkyEffectSystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _prototype = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private PowerSolarSystem _solar = default!;
    [Dependency] private StationSystem _station = default!;

    private static readonly ProtoId<SkyEffectPrototype> CultRiseEffect = "SunriseSkyBloodCultRise";
    private static readonly ProtoId<SkyEffectPrototype> CultNarsieEffect = "SunriseSkyBloodCultNarsie";
    private static readonly ProtoId<SkyEffectPrototype> SupernovaEffect = "SunriseSkySupernova";
    private static readonly ProtoId<SkyEffectPrototype> CometEffect = "SunriseSkyComet";
    private static readonly ProtoId<SkyEffectPrototype> ShipsEffect = "SunriseSkyShips";
    private static readonly ProtoId<SkyEffectPrototype> TeslaEffect = "SunriseSkyTesla";
    private static readonly ProtoId<SkyEffectPrototype> HyperspaceEffect = "SunriseSkyHyperspace";

    private static readonly TimeSpan CleanupInterval = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan ThreatPollInterval = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan CometDuration = TimeSpan.FromSeconds(150);
    private static readonly TimeSpan ShipsDuration = TimeSpan.FromSeconds(100);

    // Тесла без поля сдерживания в этом радиусе считается вырвавшейся.
    private const float TeslaContainmentRange = 10f;

    private const float SupernovaChance = 0.15f;

    // Правило или любой его предок -> эффекты, которые оно запускает.
    private readonly Dictionary<string, List<ProtoId<SkyEffectPrototype>>> _ruleTriggers = new();
    private readonly HashSet<ProtoId<SkyEffectPrototype>> _effectBuffer = new();
    private readonly HashSet<EntityUid> _mapBuffer = new();
    private readonly HashSet<EntityUid> _threatMaps = new();
    private readonly HashSet<Entity<ContainmentFieldComponent>> _fieldBuffer = new();

    // Карта -> запись эффекта, который держится, пока на карте есть угроза.
    private readonly Dictionary<EntityUid, int> _cultRiseEffects = new();
    private readonly Dictionary<EntityUid, int> _teslaEffects = new();
    private readonly List<EntityUid> _removeBuffer = new();

    private TimeSpan _nextCleanup;
    private TimeSpan _nextThreatPoll;
    private TimeSpan? _supernovaTime;
    private TimeSpan? _nextComet;
    private TimeSpan? _nextShips;
    private bool _narsieSummoned;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<PrototypesReloadedEventArgs>(OnPrototypesReloaded);
        SubscribeLocalEvent<GameRuleStartedEvent>(OnGameRuleStarted);
        SubscribeLocalEvent<GameRuleEndedEvent>(OnGameRuleEnded);
        SubscribeLocalEvent<RoundStartedEvent>(OnRoundStarted);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnRoundRestartCleanup);
        SubscribeLocalEvent<CultNarsieSummoned>(OnNarsieSummoned);
        SubscribeLocalEvent<FTLMapComponent, ComponentStartup>(OnFtlMapStartup);

        RebuildRuleTriggers();
    }

    private void OnPrototypesReloaded(PrototypesReloadedEventArgs args)
    {
        if (args.WasModified<SkyEffectPrototype>())
            RebuildRuleTriggers();
    }

    private void OnGameRuleStarted(ref GameRuleStartedEvent args)
    {
        if (_ruleTriggers.Count == 0)
            return;

        // Подходит любое правило, у которого сам прототип или один из предков указан в эффекте.
        _effectBuffer.Clear();
        foreach (var (parentId, _) in _prototype.EnumerateAllParents<EntityPrototype>(args.RuleId, includeSelf: true))
        {
            if (_ruleTriggers.TryGetValue(parentId, out var effects))
                _effectBuffer.UnionWith(effects);
        }

        foreach (var effect in _effectBuffer)
        {
            StartOnStationMaps(args.RuleEntity, effect);
        }
    }

    private void OnGameRuleEnded(ref GameRuleEndedEvent args)
    {
        StopSourceEffects(args.RuleEntity);
    }

    private void OnRoundStarted(RoundStartedEvent args)
    {
        ResetRoundState();
        if (!_cfg.GetCVar(SunriseCCVars.ParallaxSkyEvents))
            return;

        // Сверхновая редкая: о ней должны говорить, а не привыкать к ней.
        var now = _timing.CurTime;
        if (_random.Prob(SupernovaChance))
            _supernovaTime = now + TimeSpan.FromMinutes(_random.NextFloat(10f, 50f));

        _nextComet = now + TimeSpan.FromMinutes(_random.NextFloat(8f, 25f));
        _nextShips = now + TimeSpan.FromMinutes(_random.NextFloat(5f, 20f));
    }

    private void OnRoundRestartCleanup(RoundRestartCleanupEvent args)
    {
        ResetRoundState();
    }

    private void OnNarsieSummoned(CultNarsieSummoned args)
    {
        if (_narsieSummoned)
            return;

        _narsieSummoned = true;
        foreach (var map in CollectStationMaps())
        {
            StartEffect(map, CultNarsieEffect);
        }
    }

    private void OnFtlMapStartup(Entity<FTLMapComponent> ent, ref ComponentStartup args)
    {
        // Гиперпространство постоянно: эффект живёт столько же, сколько сама карта.
        StartEffect(ent, HyperspaceEffect);
    }

    protected override void UpdateSun(Entity<SkyEffectsComponent> map)
    {
        // Угол тот же, что у солнечных панелей: вспышка приходит с той стороны, куда они поворачиваются.
        map.Comp.SunAngle = _solar.TowardsSun;
        map.Comp.SunAngularVelocity = _solar.SunAngularVelocity.Theta;
        map.Comp.SunAngleTime = _timing.CurTime;
    }

    /// <summary>
    /// Запускает эффект на всех картах станций и привязывает его к источнику.
    /// </summary>
    /// <param name="source">Сущность, при завершении которой эффект начнёт угасать.</param>
    /// <param name="effect">Прототип эффекта.</param>
    public void StartOnStationMaps(EntityUid source, ProtoId<SkyEffectPrototype> effect)
    {
        var maps = CollectStationMaps();
        if (maps.Count == 0)
            return;

        var sourceEffects = EnsureComp<SkyEffectSourceComponent>(source);
        foreach (var map in maps)
        {
            sourceEffects.Effects.Add((map, StartEffect(map, effect)));
        }
    }

    /// <summary>
    /// Переводит в угасание все эффекты, запущенные от имени источника.
    /// </summary>
    public void StopSourceEffects(EntityUid source)
    {
        if (!TryComp<SkyEffectSourceComponent>(source, out var sourceEffects))
            return;

        foreach (var (map, id) in sourceEffects.Effects)
        {
            StopEffect(map, id);
        }

        RemComp(source, sourceEffects);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var now = _timing.CurTime;
        if (now >= _nextThreatPoll)
        {
            _nextThreatPoll = now + ThreatPollInterval;
            UpdateThreats();
        }

        UpdateScheduledEvents(now);

        if (now < _nextCleanup)
            return;

        _nextCleanup = now + CleanupInterval;

        var query = EntityQueryEnumerator<SkyEffectsComponent>();
        while (query.MoveNext(out var uid, out var skyEffects))
        {
            if (skyEffects.Effects.Count > 0)
                RemoveExpiredEffects((uid, skyEffects), now);
        }
    }

    private void UpdateThreats()
    {
        // Культ дошёл до пентаграмм: небо над станцией начинает краснеть.
        _threatMaps.Clear();
        var pentagrams = EntityQueryEnumerator<PentagramComponent>();
        if (!_narsieSummoned && pentagrams.MoveNext(out _, out _))
            _threatMaps.UnionWith(CollectStationMaps());

        SyncThreatEffect(_cultRiseEffects, _threatMaps, CultRiseEffect);

        // Вырвавшаяся тесла наполняет небо разрядами, как ионный шторм.
        _threatMaps.Clear();
        var teslas = EntityQueryEnumerator<TeslaEnergyBallComponent, TransformComponent>();
        while (teslas.MoveNext(out _, out _, out var xform))
        {
            if (xform.MapUid is not { } map)
                continue;

            _fieldBuffer.Clear();
            _lookup.GetEntitiesInRange(xform.Coordinates, TeslaContainmentRange, _fieldBuffer);
            if (_fieldBuffer.Count == 0)
                _threatMaps.Add(map);
        }

        SyncThreatEffect(_teslaEffects, _threatMaps, TeslaEffect);
    }

    private void UpdateScheduledEvents(TimeSpan now)
    {
        if (_supernovaTime is { } supernova && now >= supernova)
        {
            _supernovaTime = null;
            foreach (var map in CollectStationMaps())
            {
                StartEffect(map, SupernovaEffect);
            }
        }

        if (_nextComet is { } comet && now >= comet)
        {
            _nextComet = now + TimeSpan.FromMinutes(_random.NextFloat(15f, 35f));
            foreach (var map in CollectStationMaps())
            {
                StartEffect(map, CometEffect, CometDuration);
            }
        }

        if (_nextShips is { } ships && now >= ships)
        {
            _nextShips = now + TimeSpan.FromMinutes(_random.NextFloat(12f, 30f));
            foreach (var map in CollectStationMaps())
            {
                StartEffect(map, ShipsEffect, ShipsDuration);
            }
        }
    }

    /// <summary>
    /// Держит эффект запущенным ровно на тех картах, где сейчас есть угроза.
    /// </summary>
    private void SyncThreatEffect(
        Dictionary<EntityUid, int> tracked,
        HashSet<EntityUid> activeMaps,
        ProtoId<SkyEffectPrototype> effect)
    {
        _removeBuffer.Clear();
        foreach (var (map, id) in tracked)
        {
            if (activeMaps.Contains(map) && !TerminatingOrDeleted(map))
                continue;

            if (!TerminatingOrDeleted(map))
                StopEffect(map, id);

            _removeBuffer.Add(map);
        }

        foreach (var map in _removeBuffer)
        {
            tracked.Remove(map);
        }

        foreach (var map in activeMaps)
        {
            if (!tracked.ContainsKey(map))
                tracked[map] = StartEffect(map, effect);
        }
    }

    private void ResetRoundState()
    {
        _cultRiseEffects.Clear();
        _teslaEffects.Clear();
        _supernovaTime = null;
        _nextComet = null;
        _nextShips = null;
        _narsieSummoned = false;
    }

    private void RebuildRuleTriggers()
    {
        _ruleTriggers.Clear();
        foreach (var effect in _prototype.EnumeratePrototypes<SkyEffectPrototype>())
        {
            foreach (var rule in effect.GameRules)
            {
                if (!_ruleTriggers.TryGetValue(rule, out var effects))
                {
                    effects = new List<ProtoId<SkyEffectPrototype>>();
                    _ruleTriggers.Add(rule, effects);
                }

                effects.Add(effect.ID);
            }
        }
    }

    /// <summary>
    /// Собирает карты станций. Возвращает общий буфер, действительный до следующего вызова.
    /// </summary>
    private HashSet<EntityUid> CollectStationMaps()
    {
        _mapBuffer.Clear();
        foreach (var station in _station.GetStationsSet())
        {
            if (_station.GetLargestGrid(station) is { } grid && Transform(grid).MapUid is { } map)
                _mapBuffer.Add(map);
        }

        return _mapBuffer;
    }
}
