using Content.Server._Sunrise.Planets.Components;
using Content.Server._Sunrise.Shuttles.Components;
using Content.Server.Shuttles.Components;
using Content.Server.Shuttles.Systems;
using Content.Server.Station.Systems;
using Content.Shared._Sunrise.Shuttles;
using Content.Shared.GameTicking;
using Content.Shared.Parallax.Biomes;
using Content.Shared.Station.Components;
using Content.Shared.Tag;
using Robust.Server.Physics;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Prototypes;

namespace Content.Server._Sunrise.Planets;

/// <summary>
/// Связывает станцию с планетой под ней: земля принадлежит станции, корпус неподвижен,
/// у эвакуационных доков свободно, а шаттлы с консоли могут вернуться в док.
/// </summary>
public sealed partial class PlanetStationSystem : EntitySystem
{
    [Dependency] private DockingSystem _docking = default!;
    [Dependency] private PlanetGroundSystem _ground = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private ShuttleSystem _shuttle = default!;
    [Dependency] private StationSystem _station = default!;

    [Dependency] private EntityQuery<MapGridComponent> _gridQuery = default!;

    private static readonly EntProtoId DockBeacon = "SunriseFtlDockBeacon";

    /// <summary>
    /// Метка доков, которые эвакуационный шаттл занимает в первую очередь.
    /// </summary>
    private static readonly ProtoId<TagPrototype> EvacDockTag = "DockEmergency";

    /// <summary>
    /// Запас свободной земли вокруг эвакуационного шаттла в тайлах.
    /// </summary>
    private const float EvacBerthMargin = 1f;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<PlanetCreatedEvent>(OnPlanetCreated);
        SubscribeLocalEvent<StationDataComponent, EntityTerminatingEvent>(OnStationTerminating);
        SubscribeLocalEvent<RoundStartedEvent>(OnRoundStarted);
        SubscribeLocalEvent<GridSplitEvent>(OnGridSplit);
    }

    private void OnPlanetCreated(ref PlanetCreatedEvent args)
    {
        // Не AddGridToStation: она переименует карту и добавит всю землю к сеткам станции.
        var member = EnsureComp<StationMemberComponent>(args.Planet);
        member.Station = args.Station;
        Dirty(args.Planet, member);

        // На других картах консоль просит посадить шаттл в точку, а не лететь к маяку.
        if (_shuttle.IsBeaconMap(args.Planet) && _station.GetLargestGrid(args.Station) is { } hull)
            AddDockBeacon(hull);
    }

    private void OnStationTerminating(Entity<StationDataComponent> ent, ref EntityTerminatingEvent args)
    {
        var planets = AllEntityQuery<PlanetComponent, StationMemberComponent>();
        while (planets.MoveNext(out var uid, out _, out var member))
        {
            if (member.Station != ent.Owner)
                continue;

            RemComp<StationMemberComponent>(uid);
            RaiseLocalEvent(new StationGridRemovedEvent(uid, ent));
        }
    }

    private void OnRoundStarted(RoundStartedEvent args)
    {
        var planets = EntityQueryEnumerator<PlanetComponent, StationMemberComponent, BiomeComponent, MapGridComponent>();
        while (planets.MoveNext(out var uid, out _, out var member, out var biome, out var grid))
        {
            SettleGrids((uid, biome, grid));
            ClearEvacBerth((uid, biome, grid), member.Station);
        }
    }

    private void OnGridSplit(ref GridSplitEvent args)
    {
        if (!_gridQuery.HasComp(Transform(args.Grid).MapUid))
            return;

        foreach (var piece in args.NewGrids)
        {
            _shuttle.Disable(piece);
        }
    }

    /// <summary>
    /// Добавляет консолям шаттлов цель, которая ведёт к любому свободному доку станции.
    /// </summary>
    private void AddDockBeacon(EntityUid hull)
    {
        var docks = _docking.GetDocks(hull);
        if (docks.Count == 0)
            return;

        // Маяк стоит у самого корпуса. Без этой пометки консоль показала бы, что лететь к нему нельзя.
        EnsureComp<IgnoreFtlCheckComponent>(hull);
        Spawn(DockBeacon, Transform(docks[0]).Coordinates);
    }

    /// <summary>
    /// Повторяет подготовку биома для сеток, которые появились позже него, например для спасательных капсул:
    /// они неподвижны, и под ними голая земля.
    /// </summary>
    private void SettleGrids(Entity<BiomeComponent, MapGridComponent> planet)
    {
        foreach (var grid in _map.GetAllGrids(Transform(planet).MapID))
        {
            if (grid.Owner == planet.Owner || !TryComp<FixturesComponent>(grid, out var fixtures))
                continue;

            _shuttle.Disable(grid);

            var transform = _physics.GetPhysicsTransform(grid);
            foreach (var fixture in fixtures.Fixtures.Values)
            {
                for (var i = 0; i < fixture.Shape.ChildCount; i++)
                {
                    _ground.ClearArea(planet, fixture.Shape.ComputeAABB(transform, i));
                }
            }
        }
    }

    /// <summary>
    /// Держит свободным место, на которое встанет эвакуационный шаттл: всё, что под ним окажется, он раздавит.
    /// </summary>
    private void ClearEvacBerth(Entity<BiomeComponent, MapGridComponent> planet, EntityUid station)
    {
        if (!TryComp<StationEmergencyShuttleComponent>(station, out var evac) ||
            evac.EmergencyShuttle is not { } shuttle ||
            Deleted(shuttle) ||
            _station.GetLargestGrid(station) is not { } hull ||
            Transform(hull).MapUid != planet.Owner ||
            _docking.GetDockingConfig(shuttle, hull, EvacDockTag, ignored: true) is not { } config)
        {
            return;
        }

        var berth = _transform.GetWorldMatrix(hull).TransformBox(config.Area);
        _ground.ClearArea(planet, berth.Enlarged(EvacBerthMargin));

        // Шаттл, который встал бы сюда раньше, эвакуационный удалил бы вместе с экипажем.
        foreach (var docks in config.Docks)
        {
            var reservation = EnsureComp<FtlReservationComponent>(docks.DockBUid);
            reservation.ReservedBy = shuttle;
            reservation.Area = config.Area;
        }
    }
}
