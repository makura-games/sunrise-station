using Content.Server._Sunrise.ClockworkCult.GameRule;
using Content.Server.Decals;
using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared._Sunrise.Disguise;
using Content.Shared.Body.Components;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.Components.SolutionManager;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Damage;
using Content.Shared.Damage.Systems;
using Content.Shared.Maps;
using Robust.Server.Audio;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._Sunrise.ClockworkCult.Structures;

/// <summary>
/// Handles Herald's Beacon logic: power generation, cultist healing aura, holy water purging,
/// scarab wind-up, floor conversion, and anchor visuals.
/// </summary>
public sealed partial class HeraldsBeaconSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private AudioSystem _audio = default!;
    [Dependency] private DamageableSystem _damageable = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private SharedSolutionContainerSystem _solutionContainer = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedMapSystem _maps = default!;
    [Dependency] private ITileDefinitionManager _tileDef = default!;
    [Dependency] private DisguiseSystem _disguise = default!;
    [Dependency] private ClockworkCultRuleSystem _ruleSystem = default!;
    [Dependency] private DecalSystem _decals = default!;

    [Dependency] private EntityQuery<TransformComponent> _xformQuery = default!;
    [Dependency] private EntityQuery<BloodstreamComponent> _bloodstreamQuery = default!;
    [Dependency] private EntityQuery<SolutionManagerComponent> _solutionManagerQuery = default!;
    [Dependency] private EntityQuery<MapGridComponent> _gridQuery = default!;

    private static readonly ProtoId<ContentTileDefinition> FloorBrassTileId = "FloorBrass";
    private static readonly Vector2i[] NeighborOffsets =
    [
        new(-1, -1), new(0, -1), new(1, -1),
        new(-1,  0),            new(1,  0),
        new(-1,  1), new(0,  1), new(1,  1),
    ];
    private readonly Vector2i[] _shuffledOffsets = new Vector2i[8];

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<HeraldsBeaconComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<HeraldsBeaconComponent, AnchorStateChangedEvent>(OnAnchorChanged);
        SubscribeLocalEvent<TileChangedEvent>(OnTileChanged);
    }

    private void OnTileChanged(ref TileChangedEvent args)
    {
        foreach (var change in args.Changes)
        {
            if (change.NewTile.IsEmpty)
                continue;

            if (((ContentTileDefinition)_tileDef[change.NewTile.TypeId]).ID != FloorBrassTileId.Id)
                continue;

            var bounds = new Box2(change.GridIndices.X, change.GridIndices.Y, change.GridIndices.X + 1, change.GridIndices.Y + 1);
            foreach (var (decalIndex, _) in _decals.GetDecalsIntersecting(args.Entity, bounds))
                _decals.RemoveDecal(args.Entity, decalIndex);
        }
    }

    private void OnStartup(Entity<HeraldsBeaconComponent> ent, ref ComponentStartup args)
    {
        UpdateVisualState(ent.Owner);
    }

    private void OnAnchorChanged(Entity<HeraldsBeaconComponent> ent, ref AnchorStateChangedEvent args)
    {
        UpdateVisualState(ent.Owner, args.Anchored);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var rule = _ruleSystem.GetRule();
        if (rule == null)
            return;

        var curTime = _timing.CurTime;
        var beaconQuery = EntityQueryEnumerator<HeraldsBeaconComponent, TransformComponent>();
        while (beaconQuery.MoveNext(out var uid, out var beacon, out var xform))
        {
            if (Paused(uid) || !xform.Anchored || _disguise.IsDisguised(uid))
                continue;

            if (curTime < beacon.NextPulse)
                continue;

            beacon.NextPulse = curTime + beacon.PulseInterval;

            _ruleSystem.AdjustClockworkPower(beacon.PowerPerPulse, rule);

            if (beacon.PulseSound != null)
                _audio.PlayPvs(beacon.PulseSound, uid);

            HealAndPurgeNearbyCultists(xform.Coordinates, beacon);

            if (_random.Prob(beacon.TileConversionChance))
            {
                TryConvertNeighborFloor(xform.Coordinates, beacon.TargetTileId);
            }
        }
    }

    private void HealAndPurgeNearbyCultists(EntityCoordinates center, HeraldsBeaconComponent beacon)
    {
        var healDamage = beacon.HealAmount.GetTotal() > 0 ? -beacon.HealAmount : null;

        var cultists = EntityQueryEnumerator<ClockworkCultistComponent, TransformComponent>();
        while (cultists.MoveNext(out var cultistUid, out _, out var cultistXform))
        {
            if (!_transform.InRange(cultistXform.Coordinates, center, beacon.Range))
                continue;

            PurgeHolyWater(cultistUid, beacon.HolyWaterReagent);

            if (healDamage != null)
                _damageable.TryChangeDamage(cultistUid, healDamage, true);
        }
    }

    private void PurgeHolyWater(EntityUid target, string reagentId)
    {
        if (_bloodstreamQuery.TryGetComponent(target, out var bloodstream))
        {
            TryRemoveReagent(bloodstream.BloodSolution, reagentId);
            TryRemoveReagent(bloodstream.TemporarySolution, reagentId);
            TryRemoveReagent(bloodstream.MetabolitesSolution, reagentId);
        }

        if (_solutionManagerQuery.TryGetComponent(target, out var manager))
        {
            foreach (var (_, soln) in _solutionContainer.EnumerateSolutions((target, manager)))
            {
                TryRemoveReagent(soln, reagentId);
            }
        }
    }

    private void TryRemoveReagent(Entity<SolutionComponent>? soln, string reagentId)
    {
        if (soln == null)
            return;

        var qty = soln.Value.Comp.Solution.GetTotalPrototypeQuantity(reagentId);
        if (qty > 0)
            _solutionContainer.RemoveReagent(soln.Value, reagentId, qty);
    }

    private void TryConvertNeighborFloor(EntityCoordinates center, ProtoId<ContentTileDefinition> targetTileId)
    {
        if (_transform.GetGrid(center) is not { } gridUid || !_gridQuery.TryGetComponent(gridUid, out var grid))
            return;

        var centerTile = _maps.CoordinatesToTile(gridUid, grid, center);
        Array.Copy(NeighborOffsets, _shuffledOffsets, NeighborOffsets.Length);
        _random.Shuffle(_shuffledOffsets);

        foreach (var offset in _shuffledOffsets)
        {
            var indices = centerTile + offset;
            var tileRef = _maps.GetTileRef(gridUid, grid, indices);
            if (tileRef.Tile.IsEmpty)
                continue;

            var currentDef = (ContentTileDefinition)_tileDef[tileRef.Tile.TypeId];
            if (currentDef.ID != targetTileId.Id)
            {
                var brassDef = (ContentTileDefinition)_tileDef[targetTileId];
                _maps.SetTile(gridUid, grid, indices, new Tile(brassDef.TileId));
                break;
            }
        }
    }

    private void UpdateVisualState(EntityUid uid, bool? anchoredOverride = null)
    {
        var isAnchored = anchoredOverride ?? (_xformQuery.TryGetComponent(uid, out var xform) && xform.Anchored);
        _appearance.SetData(
            uid,
            HeraldsBeaconVisuals.State,
            isAnchored ? HeraldsBeaconVisualState.On : HeraldsBeaconVisualState.Off);
    }
}
