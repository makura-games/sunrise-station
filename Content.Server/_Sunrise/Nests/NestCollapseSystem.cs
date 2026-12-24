using Content.Shared.Interaction;
using Content.Shared.Movement.Pulling.Systems;
using Content.Shared.Popups;
using Content.Shared.Vehicle.Systems;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._Sunrise.Nests;

/// <summary>
/// Раздаёт награды из останков гнезда и обрушивает землю под ними.
/// </summary>
public sealed partial class NestCollapseSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private PullingSystem _pulling = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private VehicleSystem _vehicle = default!;

    [Dependency] private EntityQuery<MapGridComponent> _gridQuery = default!;
    [Dependency] private EntityQuery<PhysicsComponent> _physicsQuery = default!;

    private readonly List<EntityUid> _anchored = new();

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<NestCollapseComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<NestCollapseComponent, ActivateInWorldEvent>(OnActivate);
    }

    private void OnMapInit(Entity<NestCollapseComponent> ent, ref MapInitEvent args)
    {
        ent.Comp.CollapseTime = _timing.CurTime + ent.Comp.Delay;

        // Клиенты ещё не знают о самих останках, поэтому и текст, и звук привязаны к месту.
        var coordinates = Transform(ent).Coordinates;
        _popup.PopupCoordinates(Loc.GetString("sunrise-nests-collapse-warning"), coordinates, PopupType.LargeCaution);
        _audio.PlayPvs(ent.Comp.WarningSound, coordinates);
    }

    private void OnActivate(Entity<NestCollapseComponent> ent, ref ActivateInWorldEvent args)
    {
        if (args.Handled || !args.Complex)
            return;

        args.Handled = true;

        // Иначе пилот забрал бы одну награду мехом, а вторую сам.
        var player = _vehicle.GetOperatorOrSelf(args.User);
        if (!ent.Comp.Claimed.Add(player))
        {
            _popup.PopupEntity(Loc.GetString("sunrise-nests-collapse-claimed"), ent, player);
            return;
        }

        // Времени мало, поэтому награду сразу тянут за собой.
        var reward = Spawn(ent.Comp.Reward, Transform(ent).Coordinates);
        _pulling.TryStartPull(args.User, reward);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var query = EntityQueryEnumerator<NestCollapseComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var collapse, out var xform))
        {
            if (_timing.CurTime >= collapse.CollapseTime)
                Collapse((uid, collapse, xform));
        }
    }

    private void Collapse(Entity<NestCollapseComponent, TransformComponent> ent)
    {
        var (uid, collapse, xform) = ent;

        _audio.PlayPvs(collapse.CollapseSound, xform.Coordinates);
        QueueDel(uid);

        if (xform.GridUid is not { } gridUid || !_gridQuery.TryComp(gridUid, out var grid))
            return;

        var center = _map.TileIndicesFor(gridUid, grid, xform.Coordinates);
        for (var x = -collapse.Radius; x <= collapse.Radius; x++)
        {
            for (var y = -collapse.Radius; y <= collapse.Radius; y++)
            {
                CollapseTile((gridUid, grid), center + new Vector2i(x, y), collapse.Ground);
            }
        }
    }

    /// <summary>
    /// Обрушивает один тайл вместе со всем, что на нём закреплено. Скалы, стены и машины удерживают землю под собой.
    /// </summary>
    /// <remarks>Людей, мобов и вещи не трогает: что с ними будет дальше, решает новая земля.</remarks>
    private void CollapseTile(Entity<MapGridComponent> grid, Vector2i tile, EntProtoId ground)
    {
        if (!_map.TryGetTileRef(grid, grid.Comp, tile, out var tileRef) || tileRef.Tile.IsEmpty)
            return;

        _anchored.Clear();
        _map.GetAnchoredEntities(grid, tile, _anchored);

        foreach (var uid in _anchored)
        {
            if (_physicsQuery.TryComp(uid, out var body) && body is { CanCollide: true, Hard: true })
                return;
        }

        foreach (var uid in _anchored)
        {
            QueueDel(uid);
        }

        Spawn(ground, _map.GridTileToLocal(grid, grid.Comp, tile));
    }
}
