using Content.Server._Sunrise.Footprints;
using Content.Server.Fluids.EntitySystems;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Fluids;
using Content.Shared.Fluids.Components;
using Content.Shared.Gravity;
using Robust.Shared.Physics.Components;

namespace Content.Server._Sunrise.Cleaning;

/// <summary>
/// Моет лужи и следы под сущностью, пока она едет.
/// </summary>
public sealed partial class FoorprintAreaCleaningSystem : EntitySystem
{
    [Dependency] private SharedGravitySystem _gravity = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private AbsorbentSystem _absorbent = default!;
    [Dependency] private FootprintSystem _footprint = default!;
    [Dependency] private PuddleSystem _puddle = default!;
    [Dependency] private SharedSolutionContainerSystem _solution = default!;

    [Dependency] private EntityQuery<AbsorbentComponent> _absorbentQuery = default!;
    [Dependency] private EntityQuery<PuddleComponent> _puddleQuery = default!;
    [Dependency] private EntityQuery<PhysicsComponent> _physicsQuery = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<FootprintAreaCleanerComponent, MoveEvent>(OnEntityMove);
    }

    private void OnEntityMove(Entity<FootprintAreaCleanerComponent> ent, ref MoveEvent args)
    {
        if (!ent.Comp.Enabled)
            return;

        // MoveEvent приходит каждый тик движения, поэтому тайл проверяется только раз в заданный интервал пути.
        var position = args.Component.LocalPosition;
        if ((position - ent.Comp.LastStepPosition).Length() <= ent.Comp.Interval)
            return;

        ent.Comp.LastStepPosition = position;
        TryCleanTile(ent, args.Component);
    }

    private void TryCleanTile(EntityUid uid, TransformComponent xform)
    {
        if (!_absorbentQuery.TryComp(uid, out var absorbent))
            return;

        if (!_physicsQuery.TryComp(uid, out var body) || body.BodyStatus == BodyStatus.InAir)
            return;

        if (_gravity.IsWeightless(uid))
            return;

        if (!_map.TryFindGridAt(_transform.GetMapCoordinates(uid, xform), out var gridUid, out var grid))
            return;

        var tile = _map.GetTileRef((gridUid, grid), xform.Coordinates);

        // Уже вымытое просто сохнет и не должно мешать убрать остальное на этом тайле.
        if (_puddle.TryGetPuddle(tile, out var puddle) && NeedsCleaning(puddle))
        {
            _absorbent.Mop((uid, absorbent), uid, puddle);
            return;
        }

        if (!_footprint.TryGetTileFootprint(gridUid, tile.GridIndices, out var footprint)
            || !NeedsCleaning(footprint)
            || !_solution.TryGetSolution(uid, absorbent.SolutionName, out var absorberSolution))
            return;

        var tileCenter = _map.GridTileToLocal(gridUid, grid, tile.GridIndices);
        _absorbent.CleanFootprints(uid, uid, absorbent, absorberSolution.Value, [footprint], tileCenter);
    }

    /// <summary>
    /// Следы хранят раствор так же, как лужи, поэтому проверка у них общая.
    /// </summary>
    private bool NeedsCleaning(EntityUid uid)
    {
        return _puddleQuery.TryComp(uid, out var puddle)
            && _solution.TryGetSolution(uid, puddle.SolutionName, out _, out var solution)
            && solution.Volume > 0
            && !_puddle.CanFullyEvaporate(solution);
    }
}
