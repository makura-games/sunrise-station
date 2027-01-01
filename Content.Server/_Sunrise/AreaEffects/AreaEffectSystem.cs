using Content.Shared._Sunrise.AreaEffects;
using System.Numerics;
using Robust.Shared.Map.Components;
using Content.Shared.EntityConditions;
using Content.Shared.EntityEffects;
using Content.Shared.EntityEffects.Effects;
using Content.Shared.Interaction;
using Content.Shared.Examine;
using Content.Shared.Whitelist;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._Sunrise.AreaEffects;

/// <summary>
/// Выбирает сущности в радиусе с учётом списков допуска, условий и прямой видимости и применяет к ним EntityEffect.
/// Выполняет периодические и ручные импульсы источников AreaEffectComponent.
/// </summary>
public sealed partial class AreaEffectSystem : EntitySystem
{
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedEntityEffectsSystem _effects = default!;
    [Dependency] private SharedEntityConditionsSystem _conditions = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private EntityWhitelistSystem _whitelist = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedMapSystem _maps = default!;
    [Dependency] private ExamineSystemShared _examine = default!;

    private readonly List<EntityUid> _outOfRangeTargets = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<AreaEffectComponent, ComponentStartup>(OnStartup);
    }

    private void OnStartup(Entity<AreaEffectComponent> ent, ref ComponentStartup args)
    {
        if (ent.Comp.NextPulse == TimeSpan.Zero)
            ent.Comp.NextPulse = _timing.CurTime + ent.Comp.InitialDelay;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var query = EntityQueryEnumerator<AreaEffectComponent>();
        while (query.MoveNext(out var uid, out var area))
        {
            if (!area.Automatic || area.Interval <= TimeSpan.Zero || _timing.CurTime < area.NextPulse)
                continue;

            // Неактивный источник повторно проверяется по расписанию, а не каждый тик.
            area.NextPulse = _timing.CurTime + area.Interval;
            TryPulse((uid, area));
        }
    }

    /// <summary>Проверяет состояние источника, радиус и наличие прототипа заменяющего эффекта.</summary>
    public bool CanPulse(Entity<AreaEffectComponent?> source, float? radius = null,
        ProtoId<EntityEffectPrototype>? effect = null, bool quiet = false)
    {
        return !TerminatingOrDeleted(source.Owner) && !EntityManager.IsQueuedForDeletion(source.Owner) &&
               Resolve(source, ref source.Comp, false) && source.Comp.Enabled && !source.Comp.Pulsing &&
               !Paused(source.Owner) && float.IsFinite(radius ?? source.Comp.Targeting.Radius) &&
               (radius ?? source.Comp.Targeting.Radius) >= 0 &&
               (!source.Comp.RequireAnchored || Transform(source.Owner).Anchored) &&
               (effect == null || _prototypes.HasIndex(effect.Value));
    }

    /// <summary>Запускает один импульс с правилами выбора целей источника.</summary>
    /// <param name="source">Источник импульса.</param>
    /// <param name="radius">Радиус вместо настройки источника; null сохраняет настройку.</param>
    /// <param name="effect">Прототип набора эффектов вместо Effects источника; null сохраняет его эффекты.</param>
    /// <returns>true, если импульс запущен, даже если подходящих целей нет.</returns>
    /// <remarks>Ручной вызов не проверяет интервал и не изменяет NextPulse.</remarks>
    public bool TryPulse(Entity<AreaEffectComponent?> source, float? radius = null,
        ProtoId<EntityEffectPrototype>? effect = null)
    {
        if (!CanPulse(source, radius, effect) || !Resolve(source, ref source.Comp))
            return false;

        source.Comp.Pulsing = true;

        try
        {
            EntityEffect[] effects = effect is { } prototype ? [new NestedEffect { Proto = prototype }] : source.Comp.Effects;
            ApplyInRange(Transform(source.Owner).Coordinates, source.Comp.Targeting, effects,
                source.Owner, radius: radius, buffer: source.Comp.Targets);
        }
        finally
        {
            source.Comp.Targets.Clear();
            source.Comp.Pulsing = false;
        }

        return true;
    }

    /// <summary>Применяет набор эффектов к сущностям, прошедшим пространственную выборку и фильтры целей.</summary>
    /// <param name="center">Центр области.</param>
    /// <param name="targeting">Радиус, фильтры и правила проверки видимости.</param>
    /// <param name="effects">Эффекты, применяемые к каждой подходящей цели.</param>
    /// <param name="source">Источник для проверки условий, исключения из выборки и проверки видимости.</param>
    /// <param name="scale">Множитель величины эффектов.</param>
    /// <param name="user">Инициатор эффектов; при null используется source.</param>
    /// <param name="radius">Радиус вместо targeting.Radius; null сохраняет настройку выборки.</param>
    /// <param name="buffer">Рабочий буфер; очищается и заполняется пространственной выборкой перед обработкой целей.</param>
    /// <remarks>Удаление источника прекращает обработку оставшихся целей. Проверка видимости требует source.</remarks>
    public void ApplyInRange(EntityCoordinates center, AreaEffectTargeting targeting, EntityEffect[] effects,
        EntityUid? source = null, float scale = 1, EntityUid? user = null, float? radius = null,
        HashSet<EntityUid>? buffer = null)
    {
        var range = radius ?? targeting.Radius;
        var targets = buffer ?? new HashSet<EntityUid>();
        CollectTargets(center, targeting, targets, range);
        // Квадрат уже ограничен пространственной выборкой; LOS проверяет только препятствия.
        var lineOfSightRange = targeting.Shape == AreaEffectShape.GridSquare ? 0f : range;
        foreach (var target in targets)
        {
            if (source is { } owner && (TerminatingOrDeleted(owner) || EntityManager.IsQueuedForDeletion(owner)))
                break;

            if (TerminatingOrDeleted(target) || EntityManager.IsQueuedForDeletion(target) ||
                (!targeting.IncludeSource && target == source) ||
                !_whitelist.CheckBoth(target, targeting.Blacklist, targeting.Whitelist) ||
                !_conditions.TryConditions(target, targeting.Conditions, source) ||
                (targeting.RequireLineOfSight && (source is not { } origin ||
                    !InLineOfSight(origin, target, lineOfSightRange, targeting.LineOfSightMode))))
                continue;

            _effects.TryApplyEffects(target, effects, scale, user ?? source);
        }
    }

    private bool InLineOfSight(EntityUid source, EntityUid target, float range, AreaEffectLineOfSightMode mode)
        => mode == AreaEffectLineOfSightMode.Examine
            ? _examine.InRangeUnOccluded(source, target, range)
            : _interaction.InRangeUnobstructed(source, target, range: range);

    /// <summary>Выбирает цели в круге либо в квадрате тайлов, учитывая поворот и размер тайлов грида.</summary>
    public void CollectTargets(EntityCoordinates center, AreaEffectTargeting targeting, HashSet<EntityUid> targets, float? radius = null)
    {
        var range = radius ?? targeting.Radius;
        if (targeting.Shape == AreaEffectShape.Circle)
        {
            CollectTargets(center, range, targets);
            return;
        }

        targets.Clear();

        if (!float.IsFinite(range) || range < 0 || range > 1024 ||
            _transform.GetGrid(center) is not { } gridUid || !TryComp<MapGridComponent>(gridUid, out var grid))
            return;

        var tile = _maps.CoordinatesToTile(gridUid, grid, center);
        var extent = (int) range;
        var bounds = new Box2((Vector2)(tile - new Vector2i(extent, extent)) * grid.TileSize,
            (Vector2)(tile + new Vector2i(extent + 1, extent + 1)) * grid.TileSize);
        var xform = Transform(gridUid);
        var (position, rotation) = _transform.GetWorldPositionRotation(xform);
        var worldBounds = new Box2Rotated(bounds.Translated(position), rotation, position)
            .Enlarged(-Math.Clamp(targeting.BoundaryInset, 0, grid.TileSize * 0.49f));
        var state = (Lookup: _lookup, Bounds: worldBounds, Targets: targets);
        _maps.FindGridsIntersecting(xform.MapID, worldBounds, ref state,
            static (EntityUid uid, MapGridComponent _,
                ref (EntityLookupSystem Lookup, Box2Rotated Bounds, HashSet<EntityUid> Targets) state) =>
            {
                state.Lookup.GetEntitiesIntersecting(uid, state.Bounds, state.Targets, LookupFlags.Uncontained);

                return true;
            }, approx: true, includeMap: false);
        _lookup.GetEntitiesIntersecting(_maps.GetMapOrInvalid(xform.MapID), worldBounds, targets, LookupFlags.Uncontained);
    }

    /// <summary>Очищает и заполняет буфер доступными сущностями в точном радиусе на той же карте.</summary>
    /// <remarks>Отрицательный или неконечный радиус даёт пустую выборку.</remarks>
    public void CollectTargets(EntityCoordinates center, float radius, HashSet<EntityUid> targets)
    {
        targets.Clear();

        if (!float.IsFinite(radius) || radius < 0)
            return;

        _lookup.GetEntitiesInRange(center, radius, targets);
        _outOfRangeTargets.Clear();

        foreach (var target in targets)
        {
            if (TerminatingOrDeleted(target) || EntityManager.IsQueuedForDeletion(target) ||
                !_transform.InRange(center, Transform(target).Coordinates, radius))
                _outOfRangeTargets.Add(target);
        }

        foreach (var target in _outOfRangeTargets)
            targets.Remove(target);
        _outOfRangeTargets.Clear();
    }
}
