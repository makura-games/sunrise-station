using System.Numerics;
using Content.Server._Sunrise.GridDock;
using Content.Server._Sunrise.Parallax;
using Content.Server._Sunrise.Planets.Components;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Parallax;
using Content.Server.Shuttles.Components;
using Content.Server.Shuttles.Systems;
using Content.Server.Station.Events;
using Content.Server.Station.Systems;
using Content.Shared._Sunrise.Parallax.Biomes.Layers;
using Content.Shared.Ghost.Components;
using Content.Shared.Light.Components;
using Content.Shared.Parallax.Biomes;
using Content.Shared.Parallax.Biomes.Layers;
using Content.Shared.Salvage;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Player;
using Robust.Shared.Random;

namespace Content.Server._Sunrise.Planets;

/// <summary>
/// Превращает карту станции с <see cref="StationPlanetComponent"/> в поверхность планеты и отвечает на вопросы о ней.
/// </summary>
public sealed partial class PlanetSystem : EntitySystem
{
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private AtmosphereSystem _atmosphere = default!;
    [Dependency] private BiomeSystem _biome = default!;
    [Dependency] private DockingSystem _docking = default!;
    [Dependency] private MetaDataSystem _metaData = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private ShuttleSystem _shuttle = default!;
    [Dependency] private StationSystem _station = default!;

    [Dependency] private EntityQuery<GhostComponent> _ghostQuery = default!;
    [Dependency] private EntityQuery<PlanetComponent> _planetQuery = default!;

    public override void Initialize()
    {
        base.Initialize();

        // К этому времени шаттлы станции уже стоят у доков, а ShuttleSystem настроил полёты на её карту.
        SubscribeLocalEvent<StationPlanetComponent, StationPostInitEvent>(OnStationPostInit,
            after: [typeof(ShuttleSystem), typeof(GridDockSystem)]);
        SubscribeLocalEvent<StationPlanetComponent, ComponentShutdown>(OnStationShutdown);

        SubscribeLocalEvent<PlanetComponent, EntityPausedEvent>(OnPlanetPaused);
        SubscribeLocalEvent<PlanetComponent, EntityUnpausedEvent>(OnPlanetUnpaused);
        SubscribeLocalEvent<PlanetComponent, ComponentShutdown>(OnPlanetShutdown);
    }

    private void OnStationPostInit(Entity<StationPlanetComponent> ent, ref StationPostInitEvent args)
    {
        if (_station.GetLargestGrid(ent.Owner) is not { } mainGrid ||
            Transform(mainGrid).MapUid is not { } mapUid ||
            mapUid == mainGrid)
        {
            Log.Error($"{ToPrettyString(ent)} has no grid that could stand on a planet.");
            return;
        }

        ent.Comp.Planet = mapUid;

        // Для каждой новой станции ShuttleSystem заново разрешает садиться на её карту где угодно.
        var profile = ProtoMan.Index(ent.Comp.Profile);
        _shuttle.TryAddFTLDestination(Transform(mapUid).MapID, true, false, profile.BeaconsOnly, out _);

        // Вторая станция на той же карте живёт на уже готовой планете.
        if (!_planetQuery.HasComp(mapUid))
            CreatePlanet(ent, profile, mapUid, mainGrid);
    }

    private void OnStationShutdown(Entity<StationPlanetComponent> ent, ref ComponentShutdown args)
    {
        if (_planetQuery.TryComp(ent.Comp.Planet, out var planet) && planet.Station == ent.Owner)
            planet.Station = null;
    }

    private void OnPlanetPaused(Entity<PlanetComponent> ent, ref EntityPausedEvent args)
    {
        if (ent.Comp.DetachedMap is { } detached && !TerminatingOrDeleted(detached))
            _map.SetPaused(detached, true);
    }

    private void OnPlanetUnpaused(Entity<PlanetComponent> ent, ref EntityUnpausedEvent args)
    {
        if (ent.Comp.DetachedMap is not { } detached || TerminatingOrDeleted(detached))
            return;

        // GameTicker знает только о главной карте, поэтому вторая инициализируется вслед за ней.
        if (_map.IsInitialized(detached))
            _map.SetPaused(detached, false);
        else
            _map.InitializeMap(detached);
    }

    private void OnPlanetShutdown(Entity<PlanetComponent> ent, ref ComponentShutdown args)
    {
        QueueDel(ent.Comp.DetachedMap);
    }

    /// <summary>
    /// Находит планету, на карте которой стоит сущность.
    /// </summary>
    public bool TryGetPlanet(EntityUid uid, out Entity<PlanetComponent> planet)
    {
        planet = default;

        if (!TryComp(uid, out TransformComponent? xform) ||
            xform.MapUid is not { } mapUid ||
            !_planetQuery.TryComp(mapUid, out var comp))
        {
            return false;
        }

        planet = (mapUid, comp);
        return true;
    }

    /// <summary>
    /// Находит планету, на которой стоит станция.
    /// </summary>
    public bool TryGetStationPlanet(EntityUid station, out Entity<PlanetComponent> planet)
    {
        planet = default;

        return TryComp<StationPlanetComponent>(station, out var comp) &&
               comp.Planet is { } mapUid &&
               TryGetPlanet(mapUid, out planet);
    }

    /// <summary>
    /// Расстояние в тайлах от точки до прямоугольника станции. Внутри него - ноль.
    /// </summary>
    public float GetStationDistance(Entity<PlanetComponent> planet, Vector2 worldPosition)
    {
        return BiomeZoneLayer.GetDistance(planet.Comp.Bounds, worldPosition);
    }

    /// <summary>
    /// Идентификатор зоны, по шаблону которой построена земля в этой точке.
    /// </summary>
    public string? GetZone(Entity<PlanetComponent> planet, Vector2 worldPosition)
    {
        var biome = Comp<BiomeComponent>(planet);

        foreach (var layer in biome.Layers)
        {
            if (layer is BiomeZoneLayer zones)
                return _biome.GetZone(zones, worldPosition.Floored(), biome.Seed)?.ID;
        }

        return null;
    }

    /// <summary>
    /// Собирает, где на планете сейчас стоят игроки. Призраки не в счёт.
    /// </summary>
    public void GetPlayers(EntityUid planet, List<Vector2> positions)
    {
        positions.Clear();

        var query = EntityQueryEnumerator<ActorComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out _, out var xform))
        {
            if (xform.MapUid == planet && !_ghostQuery.HasComp(uid))
                positions.Add(_transform.GetWorldPosition(xform));
        }
    }

    private void CreatePlanet(
        Entity<StationPlanetComponent> station,
        PlanetProfilePrototype profile,
        EntityUid mapUid,
        EntityUid mainGrid)
    {
        if (profile.Zones.Count == 0)
        {
            Log.Error($"Planet profile {profile.ID} has no zones.");
            return;
        }

        var grids = new List<EntityUid>();
        foreach (var grid in _map.GetAllGrids(Transform(mapUid).MapID))
        {
            if (grid.Owner != mapUid)
                grids.Add(grid.Owner);
        }

        var detached = DetachFarGrids(mapUid, mainGrid, grids, profile.Range);
        SnapGrids(mainGrid, grids);

        var hull = GetHull(mainGrid);
        var bounds = new Box2i((Vector2i) hull.BottomLeft.Rounded(), (Vector2i) hull.TopRight.Rounded());

        var seed = station.Comp.Seed ?? _random.Next();
        SetupGround(mapUid, profile, bounds, seed);
        SetupSky(mapUid, profile);

        foreach (var grid in grids)
        {
            ReserveGround(mapUid, grid);
        }

        _metaData.SetEntityName(mapUid, Loc.GetString(profile.Name));

        var planet = AddComp<PlanetComponent>(mapUid);
        planet.Profile = profile.ID;
        planet.Seed = seed;
        planet.Station = station;
        planet.Bounds = bounds;
        planet.DetachedMap = detached;

        // Поля края карты читаются при его инициализации, поэтому заполнены до добавления.
        if (profile.Range > 0f)
        {
            var border = new RestrictedRangeComponent
            {
                Origin = bounds.Center,
                Range = profile.Range + bounds.Size.Length / 2f,
            };
            AddComp(mapUid, border, true);
        }

        EntityManager.AddComponents(mapUid, profile.Components);

        // После компонентов профиля: среди них может быть и загрузка биома со своими настройками.
        _biome.PinArea((mapUid, EnsureComp<BiomeStreamingComponent>(mapUid)), bounds.Enlarged(profile.PreloadRange));

        Log.Info($"{ToPrettyString(station)} stands on planet {profile.ID} with seed {seed}, hull {bounds}.");

        var ev = new PlanetCreatedEvent((mapUid, planet), station);
        RaiseLocalEvent(mapUid, ref ev, true);
    }

    /// <summary>
    /// Убирает сетки, которые остались бы за краем планеты, из списка и переносит их на отдельную карту.
    /// </summary>
    private EntityUid? DetachFarGrids(EntityUid mapUid, EntityUid mainGrid, List<EntityUid> grids, float range)
    {
        if (range <= 0f)
            return null;

        var area = GetHull(mainGrid).Enlarged(range);
        var far = new List<EntityUid>();
        for (var i = grids.Count - 1; i >= 0; i--)
        {
            if (area.Intersects(GetHull(grids[i])))
                continue;

            far.Add(grids[i]);
            grids.RemoveAt(i);
        }

        if (far.Count == 0)
            return null;

        // Перенос на другую карту рвёт соединения между сетками, поэтому доки сначала расстыковываются.
        var docks = new List<(Entity<DockingComponent> First, Entity<DockingComponent> Second)>();
        foreach (var grid in far)
        {
            foreach (var dock in _docking.GetDocks(grid))
            {
                if (dock.Comp.DockedWith is not { } other)
                    continue;

                docks.Add((dock, (other, Comp<DockingComponent>(other))));
                _docking.Undock(dock);
            }
        }

        var detached = _map.CreateMap(runMapInit: _map.IsInitialized(mapUid));
        _map.SetPaused(detached, _map.IsPaused(mapUid));

        foreach (var grid in far)
        {
            var xform = Transform(grid);
            Log.Info($"{ToPrettyString(grid)} is beyond the edge of the planet and moves to its own map.");
            _transform.SetCoordinates(grid, xform, new EntityCoordinates(detached, xform.LocalPosition));
        }

        foreach (var (first, second) in docks)
        {
            if (Transform(first).MapUid == Transform(second).MapUid)
                _docking.Dock(first, second);
        }

        return detached;
    }

    /// <summary>
    /// Ставит сетки ровно по тайлам земли. Взаимное расположение сохраняется, иначе разошлись бы доки.
    /// </summary>
    private void SnapGrids(EntityUid mainGrid, List<EntityUid> grids)
    {
        var main = Transform(mainGrid);
        var origin = main.LocalPosition;
        var target = origin.Rounded();
        var turn = main.LocalRotation.RoundToCardinalAngle() - main.LocalRotation;

        var poses = new List<(EntityUid Grid, Vector2 Position, Angle Rotation)>(grids.Count);
        foreach (var grid in grids)
        {
            var xform = Transform(grid);
            var rotation = (xform.LocalRotation + turn).RoundToCardinalAngle();

            // Поворот вокруг середины: криво стоящий шаттл не должен заехать в корпус станции.
            var centre = Comp<MapGridComponent>(grid).LocalAABB.Center;
            var offset = xform.LocalPosition + xform.LocalRotation.RotateVec(centre) - origin;
            var position = target + turn.RotateVec(offset) - rotation.RotateVec(centre);

            poses.Add((grid, position.Rounded(), rotation));
        }

        // Если оси сетки совпадут с осями карты, лава под полом станет жечь тех, кто стоит внутри.
        var shift = Vector2.Zero;
        while (poses.Exists(pose => pose.Position + shift == Vector2.Zero && pose.Rotation.EqualsApprox(Angle.Zero)))
        {
            shift += Vector2.UnitX;
        }

        foreach (var (grid, position, rotation) in poses)
        {
            _transform.SetLocalPositionRotation(grid, position + shift, rotation);
        }
    }

    private void SetupGround(EntityUid mapUid, PlanetProfilePrototype profile, Box2i bounds, int seed)
    {
        _biome.EnsurePlanet(mapUid, ProtoMan.Index(profile.Zones[0].Biome), seed, mapLight: profile.MapLight);

        var layers = new List<IBiomeLayer>
        {
            new BiomeZoneLayer
            {
                Bounds = bounds,
                Zones = profile.Zones,
                Noise = profile.ZoneNoise,
                Distortion = profile.ZoneDistortion,
            },
        };
        _biome.SetLayers((mapUid, Comp<BiomeComponent>(mapUid)), layers);
    }

    /// <summary>
    /// Заменяет земной воздух и смену дня и ночи, которые оставляет после себя <see cref="BiomeSystem.EnsurePlanet"/>.
    /// </summary>
    private void SetupSky(EntityUid mapUid, PlanetProfilePrototype profile)
    {
        _atmosphere.SetMapAtmosphere(mapUid, false, profile.Atmosphere);

        // Удалять компонент нельзя: при удалении он гасит свет на карте.
        var cycle = EnsureComp<LightCycleComponent>(mapUid);
        cycle.Enabled = false;
        Dirty(mapUid, cycle);

        RemComp<SunShadowComponent>(mapUid);
        RemComp<SunShadowCycleComponent>(mapUid);
    }

    /// <summary>
    /// Закрепляет землю под корпусом. Биом делает это сам только при инициализации карты,
    /// а местность вокруг станции начинает загружаться раньше.
    /// </summary>
    private void ReserveGround(EntityUid mapUid, EntityUid grid)
    {
        if (!TryComp<FixturesComponent>(grid, out var fixtures))
            return;

        var tiles = new List<(Vector2i Index, Tile Tile)>();
        var transform = _physics.GetPhysicsTransform(grid);

        foreach (var fixture in fixtures.Fixtures.Values)
        {
            for (var i = 0; i < fixture.Shape.ChildCount; i++)
            {
                tiles.Clear();
                _biome.ReserveTiles(mapUid, fixture.Shape.ComputeAABB(transform, i), tiles);
            }
        }
    }

    private Box2 GetHull(EntityUid grid)
    {
        return _transform.GetWorldMatrix(grid).TransformBox(Comp<MapGridComponent>(grid).LocalAABB);
    }
}

/// <summary>
/// Карта станции стала планетой. Приходит на карту и всем остальным, обычно до инициализации карты.
/// </summary>
[ByRefEvent]
public readonly record struct PlanetCreatedEvent(Entity<PlanetComponent> Planet, EntityUid Station);

/// <summary>
/// Начальные точки интереса стоят на местах. Приходит на карту и всем остальным, в обычном раунде до его начала.
/// </summary>
[ByRefEvent]
public readonly record struct PlanetGeneratedEvent(Entity<PlanetComponent> Planet);
