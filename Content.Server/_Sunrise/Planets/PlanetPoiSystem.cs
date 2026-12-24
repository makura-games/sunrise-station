using System.Linq;
using System.Numerics;
using Content.Server._Sunrise.Planets.Components;
using Content.Server._Sunrise.TileLayouts;
using Content.Server.GameTicking.Events;
using Content.Server.Parallax;
using Content.Server.Procedural;
using Content.Shared.Mobs.Components;
using Content.Shared.Parallax.Biomes;
using Content.Shared.Whitelist;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Server._Sunrise.Planets;

/// <summary>
/// Ищет на планете места для точек интереса и ставит их: начальные - вместе с планетой,
/// остальные - по запросу других систем.
/// </summary>
public sealed partial class PlanetPoiSystem : EntitySystem
{
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private BiomeSystem _biome = default!;
    [Dependency] private DungeonSystem _dungeon = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private PlanetSystem _planet = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private TileLayoutSystem _layout = default!;

    private const int MaxAttempts = 256;

    /// <summary>
    /// Дальше этого расстояния в тайлах игрок не увидит, как на пустом месте что-то появилось.
    /// </summary>
    private const float PlayerSight = 20f;

    private readonly HashSet<Entity<MobStateComponent>> _mobs = new();
    private readonly List<Vector2> _players = new();
    private List<Entity<MapGridComponent>> _grids = new();

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<PlanetCreatedEvent>(OnPlanetCreated);
        SubscribeLocalEvent<RoundStartingEvent>(OnRoundStarting);
    }

    private void OnPlanetCreated(ref PlanetCreatedEvent args)
    {
        var planet = args.Planet;
        var active = EnsureComp<ActivePlanetGenerationComponent>(planet);

        // Свой генератор: один и тот же сид обязан давать одну и ту же расстановку.
        var random = new RobustRandom();
        random.SetSeed(planet.Comp.Seed);

        var planned = new List<PlanetPoiPrototype>();
        foreach (var entry in ProtoMan.Index(planet.Comp.Profile).Pois)
        {
            var count = entry.Count.Next(random);
            for (var i = 0; i < count; i++)
            {
                planned.Add(ProtoMan.Index(entry.Poi));
            }
        }

        // Большой площадке найти место труднее, поэтому большие выбирают первыми.
        foreach (var poi in planned.OrderByDescending(poi => poi.Radius))
        {
            if (!TryFindSpot(planet, GetQuery(poi, avoidPlayers: false), random, out var tile))
            {
                Log.Warning($"No place for {poi.ID} on {ToPrettyString(planet)}, skipping it.");
                continue;
            }

            var spot = new PlanetPoi(poi.ID, tile, new List<EntityUid>());
            planet.Comp.Pois.Add(spot);
            active.Pending.Enqueue(spot);
        }
    }

    private void OnRoundStarting(RoundStartingEvent args)
    {
        // Сразу после этого события карта инициализируется, и точки должны быть уже на ней.
        var query = AllEntityQuery<ActivePlanetGenerationComponent, PlanetComponent>();
        while (query.MoveNext(out var uid, out var active, out var planet))
        {
            while (active.Pending.TryDequeue(out var poi))
            {
                SpawnPlanned((uid, planet), poi);
            }

            FinishGeneration((uid, planet));
        }
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        // Планета готовится ещё в лобби, когда карта стоит на паузе.
        var query = AllEntityQuery<ActivePlanetGenerationComponent, PlanetComponent>();
        while (query.MoveNext(out var uid, out var active, out var planet))
        {
            if (active.Pending.TryDequeue(out var poi))
                SpawnPlanned((uid, planet), poi);
            else
                FinishGeneration((uid, planet));
        }
    }

    /// <summary>
    /// Ищет случайный тайл, вокруг которого помещается площадка. На самом тайле нет скал и лавы,
    /// то есть к нему ведёт проход, а с остальной площадки их убирает появление точки.
    /// Постройки, сетки и живые существа площадку занимают.
    /// </summary>
    public bool TryFindSpot(Entity<PlanetComponent> planet, in PlanetSpotQuery query, out Vector2i tile)
    {
        return TryFindSpot(planet, query, _random, out tile);
    }

    /// <summary>
    /// Ставит точку интереса в случайном подходящем месте вдали от игроков.
    /// </summary>
    public bool TrySpawnPoi(Entity<PlanetComponent> planet, ProtoId<PlanetPoiPrototype> poi, out PlanetPoi spawned)
    {
        spawned = default;

        return TryFindSpot(planet, GetQuery(ProtoMan.Index(poi), avoidPlayers: true), out var tile) &&
               TrySpawnPoi(planet, poi, tile, out spawned);
    }

    /// <summary>
    /// Ставит точку интереса на указанный тайл, если площадка свободна.
    /// Расстояние до станции и промежутки между точками не проверяет: за них отвечает тот, кто выбрал тайл.
    /// </summary>
    public bool TrySpawnPoi(
        Entity<PlanetComponent> planet,
        ProtoId<PlanetPoiPrototype> poi,
        Vector2i tile,
        out PlanetPoi spawned)
    {
        spawned = default;

        var prototype = ProtoMan.Index(poi);
        if (!IsClearOfPois(planet, tile, prototype.Radius) ||
            !CanOccupy(GetGround(planet), tile, prototype.Radius, prototype.Clear))
        {
            return false;
        }

        var entities = new List<EntityUid>();
        if (!TrySpawnContent(planet, prototype, tile, entities))
            return false;

        spawned = new PlanetPoi(poi, tile, entities);
        planet.Comp.Pois.Add(spawned);
        return true;
    }

    /// <summary>
    /// Собирает запрос на место для точки интереса по её прототипу.
    /// </summary>
    public static PlanetSpotQuery GetQuery(PlanetPoiPrototype poi, bool avoidPlayers)
    {
        return new PlanetSpotQuery(
            poi.MinDistance,
            poi.MaxDistance,
            poi.Radius,
            poi.Spacing,
            avoidPlayers,
            Clear: poi.Clear);
    }

    /// <summary>
    /// Не мешает ли площадке точка интереса, которая стоит рядом. Если промежуток не указан, они могут стоять вплотную.
    /// </summary>
    public static bool IsClearOf(
        PlanetPoiPrototype other,
        Vector2i otherTile,
        Vector2i tile,
        int radius,
        float? spacing = null)
    {
        var gap = spacing is { } own ? MathF.Max(own, other.Spacing) : 0f;
        return (tile - otherTile).Length > radius + other.Radius + gap;
    }

    private bool TryFindSpot(
        Entity<PlanetComponent> planet,
        in PlanetSpotQuery query,
        IRobustRandom random,
        out Vector2i tile)
    {
        tile = default;

        // Площадка целиком остаётся снаружи станции и внутри границы карты.
        var range = ProtoMan.Index(planet.Comp.Profile).Range;
        var minDistance = MathF.Max(query.MinDistance, query.Radius);
        var maxDistance = range > 0f ? MathF.Min(query.MaxDistance, range - query.Radius) : query.MaxDistance;
        if (minDistance > maxDistance)
            return false;

        var area = query.Near is { } middle
            ? GetSquare(middle, (int) MathF.Ceiling(query.NearRadius))
            : planet.Comp.Bounds.Enlarged((int) MathF.Ceiling(maxDistance));

        var ground = GetGround(planet);
        if (query.AvoidPlayers)
            _planet.GetPlayers(planet, _players);

        for (var i = 0; i < MaxAttempts; i++)
        {
            var candidate = new Vector2i(random.Next(area.Left, area.Right), random.Next(area.Bottom, area.Top));
            var centre = candidate + Vector2Helpers.Half;

            var distance = _planet.GetStationDistance(planet, centre);
            if (distance < minDistance || distance > maxDistance)
                continue;

            if (query.Near is { } near && (candidate - near).Length > query.NearRadius)
                continue;

            if (!IsClearOfPois(planet, candidate, query.Radius, query.Spacing))
                continue;

            if (query.AvoidPlayers && IsSeen(_players, centre, query.Radius))
                continue;

            if (!_biome.IsBiomeTileFree(ground, candidate) || !CanOccupy(ground, candidate, query.Radius, query.Clear))
                continue;

            tile = candidate;
            return true;
        }

        return false;
    }

    private bool IsClearOfPois(Entity<PlanetComponent> planet, Vector2i tile, int radius, float? spacing = null)
    {
        foreach (var poi in planet.Comp.Pois)
        {
            if (!IsClearOf(ProtoMan.Index(poi.Prototype), poi.Tile, tile, radius, spacing))
                return false;
        }

        return true;
    }

    private static bool IsSeen(List<Vector2> players, Vector2 centre, int radius)
    {
        foreach (var position in players)
        {
            if (Vector2.Distance(position, centre) < PlayerSight + radius)
                return true;
        }

        return false;
    }

    /// <summary>
    /// Нет ли на площадке построек, чужих сеток и живых существ, а если убирать местность нельзя, то и скал с лавой.
    /// </summary>
    private bool CanOccupy(Entity<BiomeComponent, MapGridComponent> ground, Vector2i centre, int radius, bool clear)
    {
        Box2 box = GetSquare(centre, radius);

        _grids.Clear();
        _map.FindGridsIntersecting(ground.Owner, box, ref _grids, includeMap: false);
        if (_grids.Count > 0)
            return false;

        _mobs.Clear();
        _lookup.GetLocalEntitiesIntersecting(ground.Owner, box, _mobs, LookupFlags.Uncontained);
        if (_mobs.Count > 0)
            return false;

        foreach (var tile in GetSite(centre, radius))
        {
            if (clear ? HasStructure(ground, tile) : !_biome.IsBiomeTileFree(ground, tile))
                return false;
        }

        return true;
    }

    /// <summary>
    /// Закреплено ли на тайле что-то кроме скалы или лавы, которую туда ставит сам биом.
    /// </summary>
    private bool HasStructure(Entity<BiomeComponent, MapGridComponent> ground, Vector2i tile)
    {
        foreach (var uid in _map.GetAnchoredEntities(ground.Owner, ground.Comp2, tile))
        {
            if (!_biome.IsBiomeEntity(ground, tile, uid))
                return true;
        }

        return false;
    }

    private void SpawnPlanned(Entity<PlanetComponent> planet, PlanetPoi poi)
    {
        if (!TrySpawnContent(planet, ProtoMan.Index(poi.Prototype), poi.Tile, poi.Entities))
            planet.Comp.Pois.Remove(poi);
    }

    private void FinishGeneration(Entity<PlanetComponent> planet)
    {
        RemComp<ActivePlanetGenerationComponent>(planet);

        var ev = new PlanetGeneratedEvent(planet);
        RaiseLocalEvent(planet, ref ev, true);
    }

    /// <summary>
    /// Расчищает площадку и ставит на неё содержимое точки.
    /// </summary>
    private bool TrySpawnContent(
        Entity<PlanetComponent> planet,
        PlanetPoiPrototype poi,
        Vector2i tile,
        List<EntityUid> entities)
    {
        var ground = GetGround(planet);
        _biome.ReserveArea(ground, tile, poi.Radius);

        switch (poi.Source)
        {
            case EntityPoiSource source:
                entities.Add(SpawnAtPosition(source.Prototype, _map.GridTileToLocal(ground.Owner, ground.Comp2, tile)));
                return true;

            case LayoutPoiSource source:
                entities.AddRange(_layout.Place((ground.Owner, ground.Comp2), tile, ProtoMan.Index(source.Layout)));
                return true;

            case RoomPoiSource source:
                return TrySpawnRoom((ground.Owner, ground.Comp2), source, tile, poi.Radius, entities);

            default:
                Log.Error($"{poi.ID} has an unknown source {poi.Source.GetType()}.");
                return false;
        }
    }

    private bool TrySpawnRoom(
        Entity<MapGridComponent> ground,
        RoomPoiSource source,
        Vector2i tile,
        int radius,
        List<EntityUid> entities)
    {
        // Комната может быть повёрнута, поэтому подходит только та, что входит в квадрат внутри круга.
        var side = (int) (radius / MathF.Sqrt(2f)) * 2 + 1;
        var whitelist = new EntityWhitelist { Tags = source.Tags };
        var room = _dungeon.GetRoomPrototype(_random, whitelist, maxSize: new Vector2i(side, side));
        if (room == null)
        {
            Log.Error($"No dungeon room up to {side} tiles wide has any of the tags {string.Join(", ", source.Tags)}.");
            return false;
        }

        var corner = tile - room.Size / 2;
        var box = new Box2(corner, corner + room.Size);

        var before = new HashSet<EntityUid>();
        _lookup.GetLocalEntitiesIntersecting(ground.Owner, box, before, LookupFlags.Uncontained);

        _dungeon.SpawnRoom(ground.Owner, ground.Comp, corner, room, _random, null, rotation: true);

        var after = new HashSet<EntityUid>();
        _lookup.GetLocalEntitiesIntersecting(ground.Owner, box, after, LookupFlags.Uncontained);
        after.ExceptWith(before);
        entities.AddRange(after);
        return true;
    }

    private Entity<BiomeComponent, MapGridComponent> GetGround(EntityUid mapUid)
    {
        return (mapUid, Comp<BiomeComponent>(mapUid), Comp<MapGridComponent>(mapUid));
    }

    /// <summary>
    /// Тайлы площадки: тот же круг, что расчищает <see cref="BiomeSystem.ReserveArea"/>.
    /// </summary>
    private static IEnumerable<Vector2i> GetSite(Vector2i centre, int radius)
    {
        for (var x = -radius; x <= radius; x++)
        {
            for (var y = -radius; y <= radius; y++)
            {
                if (x * x + y * y <= radius * radius)
                    yield return centre + new Vector2i(x, y);
            }
        }
    }

    private static Box2i GetSquare(Vector2i centre, int radius)
    {
        return new Box2i(centre.X - radius, centre.Y - radius, centre.X + radius + 1, centre.Y + radius + 1);
    }
}

/// <summary>
/// Какое место нужно найти. Расстояния считаются в тайлах до центра площадки.
/// </summary>
/// <param name="MinDistance">Наименьшее расстояние от корпуса станции.</param>
/// <param name="MaxDistance">Наибольшее расстояние от корпуса станции.</param>
/// <param name="Radius">Радиус площадки.</param>
/// <param name="Spacing">Промежуток между краями площадок. Если соседней точке нужен больший, берётся её.</param>
/// <param name="AvoidPlayers">Пропускать места, которые видят игроки.</param>
/// <param name="Near">Искать рядом с этим тайлом.</param>
/// <param name="NearRadius">Насколько далеко от <paramref name="Near"/> может быть место.</param>
/// <param name="Clear">Уберут ли с площадки скалы и лаву. Если нет, подходит только место, где их нет и так.</param>
public readonly record struct PlanetSpotQuery(
    float MinDistance,
    float MaxDistance,
    int Radius,
    float Spacing,
    bool AvoidPlayers,
    Vector2i? Near = null,
    float NearRadius = 0,
    bool Clear = true);

/// <summary>
/// Точка интереса, для которой выбрано место.
/// </summary>
/// <param name="Prototype">Вид точки.</param>
/// <param name="Tile">Центр площадки.</param>
/// <param name="Entities">Созданные сущности. Часть из них к моменту обращения может быть уже удалена.</param>
public readonly record struct PlanetPoi(ProtoId<PlanetPoiPrototype> Prototype, Vector2i Tile, List<EntityUid> Entities);
