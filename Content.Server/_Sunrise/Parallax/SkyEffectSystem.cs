using Content.Server.Nuke;
using Content.Server.Station.Systems;
using Content.Shared._Sunrise.Parallax;
using Content.Shared._Sunrise.Storyteller;
using Content.Shared.GameTicking.Components;
using Content.Shared.Nuke;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._Sunrise.Parallax;

/// <summary>
/// Серверная часть эффектов неба: связывает события раунда с прототипами <see cref="SkyEffectPrototype"/>
/// и запускает их на картах станций, а также удаляет полностью угасшие записи.
/// </summary>
public sealed partial class SkyEffectSystem : SharedSkyEffectSystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _prototype = default!;
    [Dependency] private StationSystem _station = default!;

    private static readonly ProtoId<SkyEffectPrototype> NukeArmedEffect = "SunriseSkyNukeArmed";
    private static readonly ProtoId<SkyEffectPrototype> NukeDetonationEffect = "SunriseSkyNukeDetonation";
    private static readonly TimeSpan NukeDetonationDuration = TimeSpan.FromSeconds(4);
    private static readonly TimeSpan NukeArmedMargin = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan CleanupInterval = TimeSpan.FromSeconds(1);

    // Правило или любой его предок -> эффекты, которые оно запускает.
    private readonly Dictionary<string, List<ProtoId<SkyEffectPrototype>>> _ruleTriggers = new();
    private readonly HashSet<ProtoId<SkyEffectPrototype>> _effectBuffer = new();
    private readonly HashSet<EntityUid> _mapBuffer = new();
    private readonly List<EntityUid> _sourceBuffer = new();
    private TimeSpan _nextCleanup;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<PrototypesReloadedEventArgs>(OnPrototypesReloaded);
        SubscribeLocalEvent<GameRuleStartedEvent>(OnGameRuleStarted);
        SubscribeLocalEvent<GameRuleEndedEvent>(OnGameRuleEnded);
        SubscribeLocalEvent<SunriseNukeArmedEvent>(OnNukeArmed);
        SubscribeLocalEvent<NukeDisarmSuccessEvent>(OnNukeDisarmed);
        SubscribeLocalEvent<NukeExplodedEvent>(OnNukeExploded);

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

    private void OnNukeArmed(SunriseNukeArmedEvent args)
    {
        // Событие не содержит саму бомбу, поэтому подхватываем все взведённые бомбы без эффекта.
        var query = EntityQueryEnumerator<NukeComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var nuke, out var xform))
        {
            if (nuke.Status != NukeStatus.ARMED || HasComp<SkyEffectSourceComponent>(uid))
                continue;

            if (xform.MapUid is not { } map)
                continue;

            // Запас по времени страхует от бомб, которые исчезли без события обезвреживания.
            var duration = TimeSpan.FromSeconds(nuke.RemainingTime) + NukeArmedMargin;
            var id = StartEffect(map, NukeArmedEffect, duration);
            EnsureComp<SkyEffectSourceComponent>(uid).Effects.Add((map, id));
        }
    }

    private void OnNukeDisarmed(NukeDisarmSuccessEvent args)
    {
        // Источники собираем заранее: остановка удаляет компонент, по которому идёт перечисление.
        _sourceBuffer.Clear();
        var query = EntityQueryEnumerator<SkyEffectSourceComponent, NukeComponent>();
        while (query.MoveNext(out var uid, out _, out var nuke))
        {
            if (nuke.Status != NukeStatus.ARMED)
                _sourceBuffer.Add(uid);
        }

        foreach (var source in _sourceBuffer)
        {
            StopSourceEffects(source);
        }
    }

    private void OnNukeExploded(NukeExplodedEvent args)
    {
        _sourceBuffer.Clear();
        var query = EntityQueryEnumerator<SkyEffectSourceComponent, NukeComponent>();
        while (query.MoveNext(out var uid, out _, out _))
        {
            _sourceBuffer.Add(uid);
        }

        foreach (var source in _sourceBuffer)
        {
            StopSourceEffects(source);
        }

        _mapBuffer.Clear();
        if (args.OwningStation is { } station && _station.GetLargestGrid(station) is { } grid &&
            Transform(grid).MapUid is { } stationMap)
        {
            _mapBuffer.Add(stationMap);
        }
        else
        {
            CollectStationMaps(_mapBuffer);
        }

        foreach (var map in _mapBuffer)
        {
            StartEffect(map, NukeDetonationEffect, NukeDetonationDuration);
        }
    }

    /// <summary>
    /// Запускает эффект на всех картах станций и привязывает его к источнику.
    /// </summary>
    /// <param name="source">Сущность, при завершении которой эффект начнёт угасать.</param>
    /// <param name="effect">Прототип эффекта.</param>
    public void StartOnStationMaps(EntityUid source, ProtoId<SkyEffectPrototype> effect)
    {
        _mapBuffer.Clear();
        CollectStationMaps(_mapBuffer);
        if (_mapBuffer.Count == 0)
            return;

        var sourceEffects = EnsureComp<SkyEffectSourceComponent>(source);
        foreach (var map in _mapBuffer)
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

    private void CollectStationMaps(HashSet<EntityUid> maps)
    {
        foreach (var station in _station.GetStationsSet())
        {
            if (_station.GetLargestGrid(station) is { } grid && Transform(grid).MapUid is { } map)
                maps.Add(map);
        }
    }
}
