using System.Numerics;
using Content.Server._Sunrise.Planets.Components;
using Content.Server._Sunrise.Weather;
using Content.Server.Parallax;
using Content.Server.Weather;
using Content.Shared.EntityTable;
using Content.Shared.Mobs;
using Content.Shared.Parallax.Biomes;
using Robust.Shared.Containers;
using Robust.Shared.Map.Components;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._Sunrise.Planets.Population;

/// <summary>
/// Населяет поверхность планеты животными: понемногу после её создания и по чуть-чуть с каждой опасной бурей.
/// </summary>
public sealed partial class PlanetPopulationSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private BiomeSystem _biome = default!;
    [Dependency] private EntityTableSystem _entityTable = default!;
    [Dependency] private PlanetSystem _planet = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private WeatherSystem _weather = default!;

    [Dependency] private EntityQuery<PlanetPopulationComponent> _populationQuery = default!;

    private const int MaxAttempts = 64;

    private readonly List<Vector2> _players = new();
    private readonly List<Vector2> _animals = new();

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<PlanetPopulationComponent, PlanetGeneratedEvent>(OnPlanetGenerated);
        SubscribeLocalEvent<PlanetPopulationComponent, WeatherStageChangedEvent>(OnWeatherStageChanged);

        SubscribeLocalEvent<PlanetAnimalComponent, MobStateChangedEvent>(OnAnimalStateChanged);
        SubscribeLocalEvent<PlanetAnimalComponent, EntGotInsertedIntoContainerMessage>(OnAnimalContained);
        SubscribeLocalEvent<PlanetAnimalComponent, ComponentShutdown>(OnAnimalShutdown);
    }

    private void OnPlanetGenerated(Entity<PlanetPopulationComponent> ent, ref PlanetGeneratedEvent args)
    {
        foreach (var zone in ent.Comp.Zones.Values)
        {
            zone.Pending = zone.Target;
        }
    }

    private void OnWeatherStageChanged(Entity<PlanetPopulationComponent> ent, ref WeatherStageChangedEvent args)
    {
        if (args.Stage != WeatherStage.Active || !args.Hazardous)
            return;

        foreach (var zone in ent.Comp.Zones.Values)
        {
            var missing = zone.Target - zone.Animals.Count - zone.Pending;
            if (missing > 0)
                zone.Pending += (int) MathF.Ceiling(missing * ent.Comp.RefillShare);
        }
    }

    private void OnAnimalStateChanged(Entity<PlanetAnimalComponent> ent, ref MobStateChangedEvent args)
    {
        if (args.NewMobState == MobState.Dead)
            RemComp(ent, ent.Comp);
    }

    private void OnAnimalContained(Entity<PlanetAnimalComponent> ent, ref EntGotInsertedIntoContainerMessage args)
    {
        RemComp(ent, ent.Comp);
    }

    private void OnAnimalShutdown(Entity<PlanetAnimalComponent> ent, ref ComponentShutdown args)
    {
        if (_populationQuery.TryComp(ent.Comp.Map, out var population) &&
            population.Zones.TryGetValue(ent.Comp.Zone, out var zone))
        {
            zone.Animals.Remove(ent);
        }
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var query = EntityQueryEnumerator<
            PlanetPopulationComponent,
            PlanetComponent,
            BiomeComponent,
            MapGridComponent>();
        while (query.MoveNext(out var uid, out var population, out var planet, out var biome, out var grid))
        {
            if (_timing.CurTime < population.NextSpawn)
                continue;

            population.NextSpawn = _timing.CurTime + population.SpawnInterval;

            foreach (var (id, zone) in population.Zones)
            {
                if (zone.Pending <= 0)
                    continue;

                TrySpawnAnimal((uid, population, planet, biome, grid), id, zone);
                break;
            }
        }
    }

    /// <summary>
    /// Запрещает животным какое-то время появляться возле станции. Тех, кто там уже живёт, не трогает.
    /// </summary>
    /// <param name="map">Карта планеты. Если животных на ней нет, ничего не произойдёт.</param>
    /// <param name="distance">Расстояние в тайлах от корпуса станции, ближе которого никто не появится.</param>
    /// <param name="duration">Срок запрета. Новый запрет продлевает и расширяет прежний, но не сокращает его.</param>
    public void Suppress(EntityUid map, float distance, TimeSpan duration)
    {
        if (!_populationQuery.TryComp(map, out var population))
            return;

        var until = _timing.CurTime + duration;
        if (_timing.CurTime < population.SuppressedUntil)
        {
            distance = MathF.Max(distance, population.SuppressedDistance);
            until = population.SuppressedUntil > until ? population.SuppressedUntil : until;
        }

        population.SuppressedDistance = distance;
        population.SuppressedUntil = until;
    }

    private void TrySpawnAnimal(
        Entity<PlanetPopulationComponent, PlanetComponent, BiomeComponent, MapGridComponent> ent,
        string id,
        PlanetPopulationZone zone)
    {
        // Пока на планете никого нет, населять её незачем.
        _planet.GetPlayers(ent, _players);
        if (_players.Count == 0)
            return;

        // Кому сейчас не нашлось места, тот вернётся с одной из следующих бурь.
        zone.Pending--;

        FindAnimals(ent.Comp1);
        if (!TryFindSpot(ent, id, zone.Spacing, out var tile))
            return;

        var coordinates = _map.GridTileToLocal(ent, ent.Comp4, tile);
        foreach (var prototype in _entityTable.GetSpawns(ProtoMan.Index(zone.Table)))
        {
            var animal = SpawnAtPosition(prototype, coordinates);
            zone.Animals.Add(animal);

            var tracker = EnsureComp<PlanetAnimalComponent>(animal);
            tracker.Map = ent;
            tracker.Zone = id;
        }
    }

    /// <summary>
    /// Ищет животному место. Чанк может быть не загружен: земля появится под животным вместе с первым,
    /// кто подойдёт, а скалу на свободный тайл биом не поставит.
    /// </summary>
    private bool TryFindSpot(
        Entity<PlanetPopulationComponent, PlanetComponent, BiomeComponent, MapGridComponent> ent,
        string id,
        float spacing,
        out Vector2i tile)
    {
        tile = default;

        var (uid, population, planet, biome, grid) = ent;
        var reach = GetReach(ProtoMan.Index(planet.Profile), id);
        var area = planet.Bounds.Enlarged((int) MathF.Ceiling(reach));
        var suppressed = _timing.CurTime < population.SuppressedUntil ? population.SuppressedDistance : 0f;

        for (var i = 0; i < MaxAttempts; i++)
        {
            var candidate = new Vector2i(_random.Next(area.Left, area.Right), _random.Next(area.Bottom, area.Top));
            var centre = candidate + Vector2Helpers.Half;

            var distance = _planet.GetStationDistance((uid, planet), centre);
            if (distance < suppressed || distance > reach)
                continue;

            if (IsNear(_players, centre, population.PlayerDistance) || IsNear(_animals, centre, spacing))
                continue;

            if (IsInsidePoi(planet, candidate) || _planet.GetZone((uid, planet), centre) != id)
                continue;

            if (!IsOpenGround((uid, biome, grid), candidate))
                continue;

            tile = candidate;
            return true;
        }

        return false;
    }

    /// <summary>
    /// Дальше какого расстояния от станции зоны точно нет.
    /// </summary>
    private static float GetReach(PlanetProfilePrototype profile, string id)
    {
        foreach (var zone in profile.Zones)
        {
            if (zone.ID != id || zone.MaxDistance is not { } distance)
                continue;

            var reach = distance + profile.ZoneDistortion;
            return profile.Range > 0f ? MathF.Min(reach, profile.Range) : reach;
        }

        return profile.Range;
    }

    private static bool IsNear(List<Vector2> positions, Vector2 centre, float range)
    {
        foreach (var position in positions)
        {
            if (Vector2.DistanceSquared(position, centre) < range * range)
                return true;
        }

        return false;
    }

    private bool IsInsidePoi(PlanetComponent planet, Vector2i tile)
    {
        foreach (var poi in planet.Pois)
        {
            if ((tile - poi.Tile).Length <= ProtoMan.Index(poi.Prototype).Radius)
                return true;
        }

        return false;
    }

    /// <summary>
    /// Свободна ли земля и открыто ли над ней небо. В укрытии или под днищем шаттла животному взяться неоткуда.
    /// </summary>
    private bool IsOpenGround(Entity<BiomeComponent, MapGridComponent> ground, Vector2i tile)
    {
        if (!_biome.IsBiomeTileFree(ground, tile))
            return false;

        if (_map.TryFindGridAt(ground, tile + Vector2Helpers.Half, out var top, out _) && top != ground.Owner)
            return false;

        return _weather.CanWeatherAffect((ground, ground.Comp2, null), _map.GetTileRef(ground, ground.Comp2, tile));
    }

    private void FindAnimals(PlanetPopulationComponent population)
    {
        _animals.Clear();

        foreach (var zone in population.Zones.Values)
        {
            foreach (var animal in zone.Animals)
            {
                _animals.Add(_transform.GetWorldPosition(animal));
            }
        }
    }
}
