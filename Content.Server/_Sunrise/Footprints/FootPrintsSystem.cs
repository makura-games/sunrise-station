using Content.Server.Atmos.Components;
using Content.Server.Gravity;
using Content.Shared._Sunrise.Footprints;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.Components.SolutionManager;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.FixedPoint;
using Content.Shared.Forensics.Components;
using Content.Shared.Forensics.Systems;
using Content.Shared.Inventory;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Random;
using Content.Shared.Standing;
using Robust.Server.GameObjects;
using Robust.Shared.Physics.Components;
using Robust.Shared.Prototypes;
using Content.Server.Fluids.EntitySystems;
using System.Numerics;

namespace Content.Server._Sunrise.Footprints;

/// <summary>
/// Handles creation and management of footprints left by entities as they move.
/// </summary>
public sealed partial class FootprintSystem : EntitySystem
{
    #region Dependencies

    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private SharedSolutionContainerSystem _solution = default!;
    [Dependency] private TransformSystem _transform = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private MapSystem _mapSystem = default!;
    [Dependency] private GravitySystem _gravity = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private PuddleSystem _puddleSystem = default!;
    [Dependency] private ForensicsSystem _forensics = default!;

    #endregion

    #region Entity Queries

    [Dependency] private EntityQuery<PhysicsComponent> _physicsQuery = default!;
    [Dependency] private EntityQuery<SolutionManagerComponent> _solutionQuery = default!;
    [Dependency] private EntityQuery<StandingStateComponent> _standingQuery = default!;
    [Dependency] private EntityQuery<FootprintComponent> _footprintQuery = default!;
    [Dependency] private EntityQuery<ForensicsComponent> _forensicsQuery = default!;
    [Dependency] private EntityQuery<PressureProtectionComponent> _pressureQuery = default!;

    #endregion

    public static readonly float FootsVolume = 5f;
    public static readonly float BodySurfaceVolume = 15f;

    private readonly HashSet<Entity<FootprintComponent>> _footprintBuffer = new();

    #region Initialization
    /// <summary>
    /// Initializes the footprint system and sets up required queries and subscriptions.
    /// </summary>
    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<FootprintEmitterComponent, ComponentStartup>(OnEmitterStartup);
        SubscribeLocalEvent<FootprintEmitterComponent, MoveEvent>(OnEntityMove);
        SubscribeLocalEvent<FootprintEmitterComponent, MapInitEvent>(OnFootprintEmitterMapInit);
        SubscribeLocalEvent<FootprintComponent, SolutionChangedEvent>(OnFootprintSolutionChanged);
    }

    private void OnFootprintEmitterMapInit(Entity<FootprintEmitterComponent> entity, ref MapInitEvent args)
    {
        _solution.EnsureSolution(entity.Owner, entity.Comp.FootsSolutionName, out var feetSolution);
        _solution.SetCapacity(feetSolution, FixedPoint2.New(FootsVolume));

        _solution.EnsureSolution(entity.Owner, entity.Comp.BodySurfaceSolutionName, out var bodySolution);
        _solution.SetCapacity(bodySolution, FixedPoint2.New(BodySurfaceVolume));
    }

    /// <summary>
    /// Handles initialization of footprint emitter components.
    /// </summary>
    private void OnEmitterStartup(Entity<FootprintEmitterComponent> ent, ref ComponentStartup args)
    {
        // Add small random variation to step interval
        ent.Comp.WalkStepInterval = Math.Max(0f, ent.Comp.WalkStepInterval + _random.NextFloat(-0.05f, 0.05f));
    }

    #endregion

    #region Event Handlers

    private void OnFootprintSolutionChanged(Entity<FootprintComponent> footprint, ref SolutionChangedEvent args)
    {
        var solution = args.Solution.Comp.Solution;
        if (args.Solution.Comp.Id != footprint.Comp.ContainerName
            || !_puddleSystem.CanFullyEvaporate(solution))
            return;

        ClearWashedDna(footprint.Owner, solution);

        var marks = footprint.Comp.Marks;
        if (solution.Volume <= 0 || !marks.Exists(mark => !mark.Evaporates))
            return;

        var washedColor = solution.GetColor(ProtoMan);
        var changed = false;
        for (var i = 0; i < marks.Count; i++)
        {
            var mark = marks[i];
            if (mark.Evaporates)
                continue;

            var color = washedColor.WithAlpha(mark.Color.A);
            if (mark.Color == color)
                continue;

            marks[i] = mark with { Color = color };
            changed = true;
        }

        if (changed)
            Dirty(footprint);
    }

    /// <summary>
    /// Handles entity movement and creates footprints when appropriate.
    /// </summary>
    private void OnEntityMove(Entity<FootprintEmitterComponent> ent, ref MoveEvent args)
    {
        if (TerminatingOrDeleted(ent))
            return;

        TryEmitFootprint(ent);
    }

    #endregion

    #region Public API

    /// <summary>
    /// Attempts to emit a footprint for the given emitter.
    /// </summary>
    public bool TryEmitFootprint(Entity<FootprintEmitterComponent> ent)
    {
        if (!CanEmitFootprint(ent, out var stand, out var solComp, out var solution, out var gridUid, out var grid, out var tileRef, out var transform))
            return false;

        EmitFootprint(ent, stand, solComp, solution, gridUid, grid, tileRef, transform);
        return true;
    }

    /// <summary>
    /// Находит сущность со следами на тайле.
    /// </summary>
    public bool TryGetTileFootprint(EntityUid gridUid, Vector2i tile, out Entity<FootprintComponent> footprint)
    {
        _footprintBuffer.Clear();
        _lookup.GetLocalEntitiesIntersecting(gridUid, tile, _footprintBuffer, flags: LookupFlags.Sundries);

        foreach (var ent in _footprintBuffer)
        {
            if (TerminatingOrDeleted(ent) || EntityManager.IsQueuedForDeletion(ent))
                continue;

            footprint = ent;
            return true;
        }

        footprint = default;
        return false;
    }

    /// <summary>
    /// Удаляет все следы на тайле вместе с реагентами.
    /// </summary>
    public void DeleteTileFootprints(TileRef tile)
    {
        _footprintBuffer.Clear();
        _lookup.GetLocalEntitiesIntersecting(tile.GridUid, tile.GridIndices, _footprintBuffer, flags: LookupFlags.Sundries);

        foreach (var ent in _footprintBuffer)
        {
            QueueDel(ent);
        }
    }

    #endregion

    #region Interaction Flow Logic

    /// <summary>
    /// Checks if a footprint can be created and resolves the emitter's state.
    /// </summary>
    public bool CanEmitFootprint(
        Entity<FootprintEmitterComponent> ent,
        out bool stand,
        out Entity<SolutionComponent> solComp,
        out Solution solution,
        out EntityUid gridUid,
        out MapGridComponent grid,
        out TileRef tileRef,
        out TransformComponent transform)
    {
        stand = default;
        solComp = default;
        solution = default!;
        gridUid = default;
        grid = default!;
        tileRef = default;
        transform = default!;

        if (!_solutionQuery.TryComp(ent, out var container))
            return false;

        stand = !_standingQuery.TryComp(ent, out var standing) || standing.Standing;

        var solCont = (ent, container);
        if (stand)
        {
            if (!_solution.ResolveSolution(solCont, ent.Comp.FootsSolutionName, ref ent.Comp.FootsSolution, out var footsSolution))
                return false;

            solution = footsSolution;
            solComp = ent.Comp.FootsSolution.Value;
        }
        else
        {
            if (!_solution.ResolveSolution(solCont, ent.Comp.BodySurfaceSolutionName, ref ent.Comp.BodySurfaceSolution, out var bodySurfaceSolution))
                return false;

            solution = bodySurfaceSolution;
            solComp = ent.Comp.BodySurfaceSolution.Value;
        }

        if (solution.Volume <= 0)
            return false;

        // Самая дешёвая проверка идёт первой: MoveEvent приходит каждый тик движения.
        transform = Transform(ent);
        var distanceMoved = (transform.LocalPosition - ent.Comp.LastStepPosition).Length();
        var requiredDistance = stand ? ent.Comp.WalkStepInterval : ent.Comp.DragMarkInterval;

        if (!(distanceMoved > requiredDistance))
            return false;

        if (!_physicsQuery.TryComp(ent, out var body))
            return false;

        if (body.BodyStatus == BodyStatus.InAir || _gravity.IsWeightless(ent.Owner))
            return false;

        var mapCoords = _transform.GetMapCoordinates((ent, transform));
        if (!_mapSystem.TryFindGridAt(mapCoords, out gridUid, out var mapGrid))
            return false;

        // Позиция отпечатка считается от локальной позиции, поэтому родителем должен быть сам грид.
        if (transform.ParentUid != gridUid)
            return false;

        grid = mapGrid;

        tileRef = _mapSystem.GetTileRef((gridUid, grid), transform.Coordinates);

        if (_puddleSystem.TryGetPuddle(tileRef, out _))
            return false;

        return true;
    }

    /// <summary>
    /// Emits a footprint and manages the state update.
    /// </summary>
    public void EmitFootprint(
        Entity<FootprintEmitterComponent> ent,
        bool stand,
        Entity<SolutionComponent> solComp,
        Solution solution,
        EntityUid gridUid,
        MapGridComponent grid,
        TileRef tileRef,
        TransformComponent transform)
    {
        ent.Comp.IsRightStep = !ent.Comp.IsRightStep;

        // Цвет зависит от количества жидкости до переноса.
        var mark = CreateMark(ent, solution, grid, tileRef, transform, stand);

        if (!TryGetTileFootprint(gridUid, tileRef.GridIndices, out var footprint))
        {
            var uid = Spawn(ent.Comp.FootprintPrototype, _mapSystem.GridTileToLocal(gridUid, grid, tileRef.GridIndices));
            footprint = (uid, _footprintQuery.Comp(uid));
        }

        RemoveWashedMarks(footprint);
        TransferReagents(footprint, ent, solComp, stand);
        AddMark(footprint, mark);
        UpdateEmitterState(ent.Comp, transform);
    }

    #endregion

    #region Footprint Creation and Management

    /// <summary>
    /// Собирает внешний вид отпечатка по состоянию того, кто его оставил.
    /// </summary>
    private FootprintMark CreateMark(
        Entity<FootprintEmitterComponent> emitter,
        Solution emitterSolution,
        MapGridComponent grid,
        TileRef tileRef,
        TransformComponent transform,
        bool stand)
    {
        var tileCenter = _mapSystem.GridTileToLocal(tileRef.GridUid, grid, tileRef.GridIndices).Position;
        var offset = CalculateFootprintPosition(emitter.Comp, transform, stand) - tileCenter;
        var rotation = stand
            ? transform.LocalRotation + Angle.FromDegrees(180f)
            : (transform.LocalPosition - emitter.Comp.LastStepPosition).ToAngle() + Angle.FromDegrees(-90f);

        var state = GetStateId(DetermineVisualState(emitter, stand), emitter.Comp);
        return new FootprintMark(offset, rotation, state, GetMarkColor(emitterSolution), _puddleSystem.CanFullyEvaporate(emitterSolution));
    }

    /// <summary>
    /// Убирает отпечатки вымытой грязи. Иначе новая грязь не дала бы раствору высохнуть, и они остались бы вместе с ней.
    /// Следы самой воды остаются.
    /// </summary>
    private void RemoveWashedMarks(Entity<FootprintComponent> footprint)
    {
        if (!_solution.ResolveSolution(footprint.Owner,
                footprint.Comp.ContainerName,
                ref footprint.Comp.SolutionContainer,
                out var solution)
            || !_puddleSystem.CanFullyEvaporate(solution))
            return;

        ClearWashedDna(footprint.Owner, solution);
        // Изменения отправит AddMark, он всегда вызывается следом.
        footprint.Comp.Marks.RemoveAll(mark => !mark.Evaporates);
    }

    /// <summary>
    /// Убирает из следа ДНК вымытой грязи, оставляя только ДНК из текущего раствора.
    /// </summary>
    private void ClearWashedDna(EntityUid uid, Solution solution)
    {
        if (!_forensicsQuery.TryComp(uid, out var forensics) || forensics.DNAs.Count == 0)
            return;

        var remaining = _forensics.GetSolutionsDNA(solution);
        if (forensics.DNAs.SetEquals(remaining))
            return;

        forensics.DNAs.Clear();
        forensics.DNAs.UnionWith(remaining);
        Dirty(uid, forensics);
    }

    private void AddMark(Entity<FootprintComponent> footprint, FootprintMark mark)
    {
        var marks = footprint.Comp.Marks;
        if (marks.Count >= FootprintComponent.MaxMarks)
            marks.RemoveAt(0);

        marks.Add(mark);
        Dirty(footprint);
    }

    private Color GetMarkColor(Solution emitterSolution)
    {
        var t = emitterSolution.Volume.Float() / emitterSolution.MaxVolume.Float();
        t = Easings.OutQuad(t);
        t = MathF.Pow(t, 0.7f);
        var alpha = Math.Clamp(0.05f + t * 0.7f, 0f, 1f);

        return emitterSolution.GetColor(ProtoMan).WithAlpha(alpha);
    }

    private string GetStateId(FootprintVisualType visualType, FootprintEmitterComponent emitter)
    {
        return visualType switch
        {
            FootprintVisualType.BareFootprint => emitter.IsRightStep
                ? _random.Pick(emitter.RightBareFootState)
                : _random.Pick(emitter.LeftBareFootState),

            FootprintVisualType.ShoeFootprint => _random.Pick(emitter.ShoeFootState),
            FootprintVisualType.SuitFootprint => _random.Pick(emitter.PressureSuitFootState),
            FootprintVisualType.DragMark => _random.Pick(emitter.DraggingStates),

            _ => throw new InvalidOperationException($"Unknown footprint visual type: {visualType}")
        };
    }

    #endregion

    #region State Management

    /// <summary>
    /// Updates emitter state after creating a footprint.
    /// </summary>
    private void UpdateEmitterState(FootprintEmitterComponent emitter, TransformComponent transform)
    {
        emitter.LastStepPosition = transform.LocalPosition;
    }

    /// <summary>
    /// Переносит реагенты вместе с ДНК в общий раствор следов тайла. Всё, что не поместилось, остаётся на ногах или теле.
    /// </summary>
    private void TransferReagents(
        Entity<FootprintComponent> footprint,
        Entity<FootprintEmitterComponent> emitter,
        Entity<SolutionComponent> emitterSolution,
        bool stand)
    {
        if (!_solution.ResolveSolution(footprint.Owner,
                footprint.Comp.ContainerName,
                ref footprint.Comp.SolutionContainer,
                out var solution))
            return;

        var volume = FixedPoint2.New(stand ? emitter.Comp.TransferVolumeFoot : emitter.Comp.TransferVolumeDragMark);
        volume = FixedPoint2.Min(volume, solution.AvailableVolume);
        if (volume <= FixedPoint2.Zero)
            return;

        var split = _solution.SplitSolution(emitterSolution, volume);

        _solution.AddSolution(footprint.Comp.SolutionContainer.Value, split);
    }
    #endregion

    #region Utility Methods

    /// <summary>
    /// Calculates the position where a footprint should be placed.
    /// </summary>
    private static Vector2 CalculateFootprintPosition(
        FootprintEmitterComponent emitter,
        TransformComponent transform,
        bool stand)
    {
        if (!stand)
            return transform.LocalPosition;

        var offset = emitter.IsRightStep
            ? new Angle(Angle.FromDegrees(180f) + transform.LocalRotation)
                .RotateVec(emitter.PlacementOffset)
            : new Angle(transform.LocalRotation).RotateVec(emitter.PlacementOffset);

        return transform.LocalPosition + offset;
    }

    /// <summary>
    /// Determines the visual state for a footprint based on entity equipment.
    /// </summary>
    private FootprintVisualType DetermineVisualState(EntityUid uid, bool stand)
    {
        if (!stand)
            return FootprintVisualType.DragMark;

        var state = FootprintVisualType.BareFootprint;

        if (_inventory.TryGetSlotEntity(uid, "shoes", out _))
            state = FootprintVisualType.ShoeFootprint;

        if (_inventory.TryGetSlotEntity(uid, "outerClothing", out var suit)
            && _pressureQuery.TryComp(suit, out _))
            state = FootprintVisualType.SuitFootprint;

        return state;
    }
    #endregion
}
