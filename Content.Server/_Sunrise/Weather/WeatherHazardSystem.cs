using Content.Server.Weather;
using Content.Shared._Sunrise.Weather;
using Content.Shared.EntityEffects;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.StatusEffectNew.Components;
using Robust.Shared.Containers;
using Robust.Shared.Map.Components;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Server._Sunrise.Weather;

/// <summary>
/// Применяет эффекты опасной погоды к игрокам под открытым небом.
/// </summary>
public sealed partial class WeatherHazardSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SharedEntityEffectsSystem _effects = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private WeatherProtectionSystem _protection = default!;
    [Dependency] private WeatherSystem _weather = default!;

    [Dependency] private EntityQuery<MapGridComponent> _gridQuery = default!;

    private readonly List<EntityUid> _targets = new();

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<WeatherHazardComponent, MapInitEvent>(OnMapInit);
    }

    private void OnMapInit(Entity<WeatherHazardComponent> ent, ref MapInitEvent args)
    {
        ent.Comp.NextTick = _timing.CurTime + ent.Comp.Interval;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var query = EntityQueryEnumerator<WeatherHazardComponent, StatusEffectComponent>();
        while (query.MoveNext(out var uid, out var hazard, out var status))
        {
            if (_timing.CurTime < hazard.NextTick)
                continue;

            hazard.NextTick += hazard.Interval;
            ApplyHazard((uid, hazard, status));
        }
    }

    private void ApplyHazard(Entity<WeatherHazardComponent, StatusEffectComponent> weather)
    {
        if (weather.Comp2.AppliedTo is not { } map || Prototype(weather) is not { } prototype)
            return;

        var strength = _weather.GetWeatherPercent((weather, weather.Comp2));
        if (strength <= 0f)
            return;

        // Эффект может убить или превратить моба, поэтому сначала собираем цели, а потом действуем на них
        FindTargets(map);
        foreach (var target in _targets)
        {
            if (TerminatingOrDeleted(target))
                continue;

            var scale = strength * _protection.GetCoefficient(target, prototype.ID);
            if (scale > 0f)
                _effects.ApplyEffects(target, weather.Comp1.Effects, scale);
        }
    }

    private void FindTargets(EntityUid map)
    {
        _targets.Clear();

        // У призраков нет MobState, поэтому сюда они не попадают
        var query = EntityQueryEnumerator<ActorComponent, MobStateComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out _, out var mobState, out var xform))
        {
            if (xform.MapUid == map && !_mobState.IsDead(uid, mobState) && IsExposed(uid, xform))
                _targets.Add(uid);
        }
    }

    /// <summary>
    /// Стоит ли моб под открытым небом. Мех, шкаф и любой другой контейнер укрывают.
    /// </summary>
    private bool IsExposed(EntityUid uid, TransformComponent xform)
    {
        if (_container.IsEntityOrParentInContainer(uid, xform: xform))
            return false;

        if (xform.GridUid is not { } gridUid || !_gridQuery.TryComp(gridUid, out var grid))
            return true;

        return _weather.CanWeatherAffect((gridUid, grid, null), _map.GetTileRef(gridUid, grid, xform.Coordinates));
    }
}
