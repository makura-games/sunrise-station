using Content.Server._Sunrise.ClockworkCult.GameRule;
using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared._Sunrise.Disguise;
using Content.Shared.Body.Components;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.Components.SolutionManager;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Damage.Systems;
using Content.Shared.Maps;
using Robust.Server.Audio;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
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

    [Dependency] private EntityQuery<TransformComponent> _xformQuery = default!;
    [Dependency] private EntityQuery<BloodstreamComponent> _bloodstreamQuery = default!;
    [Dependency] private EntityQuery<SolutionManagerComponent> _solutionManagerQuery = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<HeraldsBeaconComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<HeraldsBeaconComponent, AnchorStateChangedEvent>(OnAnchorChanged);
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
            if (!xform.Anchored || _disguise.IsDisguised(uid))
                continue;

            if (curTime < beacon.NextPulse)
                continue;

            beacon.NextPulse = curTime + beacon.PulseInterval;

            _ruleSystem.AdjustClockworkPower(beacon.PowerPerPulse, rule);

            if (beacon.PulseSound != null)
                _audio.PlayPvs(beacon.PulseSound, uid);

            HealAndPurgeNearbyCultists(xform.Coordinates, beacon);
            WindUpNearbyScarabs(xform.Coordinates, beacon);

            if (_random.Prob(beacon.TileConversionChance))
            {
                TryConvertNeighborFloor(xform.Coordinates, beacon.TargetTileId);
            }
        }
    }

    private void HealAndPurgeNearbyCultists(EntityCoordinates center, HeraldsBeaconComponent beacon)
    {
        var canHeal = beacon.HealAmount.GetTotal() > 0;

        var cultists = EntityQueryEnumerator<ClockworkCultistComponent, TransformComponent>();
        while (cultists.MoveNext(out var cultistUid, out _, out var cultistXform))
        {
            if (!cultistXform.Coordinates.InRange(EntityManager, center, beacon.Range))
                continue;

            PurgeHolyWater(cultistUid, beacon.HolyWaterReagent);

            if (canHeal)
                _damageable.TryChangeDamage(cultistUid, -beacon.HealAmount, true);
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

    private void WindUpNearbyScarabs(EntityCoordinates center, HeraldsBeaconComponent beacon)
    {
        var scarabs = EntityQueryEnumerator<CogscarabComponent, TransformComponent>();
        while (scarabs.MoveNext(out var scarabUid, out var scarab, out var scarabXform))
        {
            if (scarabXform.Coordinates.InRange(EntityManager, center, beacon.ScarabRange))
            {
                scarab.WindUpSeconds = beacon.ScarabWindUpSeconds;
                scarab.WindUpRemaining = TimeSpan.FromSeconds(beacon.ScarabWindUpSeconds);
                Dirty(scarabUid, scarab);
            }
        }
    }

    private void TryConvertNeighborFloor(EntityCoordinates center, string targetTileId)
    {
        if (_transform.GetGrid(center) is not { } gridUid || !TryComp<MapGridComponent>(gridUid, out var grid))
            return;

        var centerTile = _maps.CoordinatesToTile(gridUid, grid, center);
        var offsets = new Vector2i[]
        {
            new(-1, -1), new(0, -1), new(1, -1),
            new(-1,  0),            new(1,  0),
            new(-1,  1), new(0,  1), new(1,  1)
        };
        _random.Shuffle(offsets);

        foreach (var offset in offsets)
        {
            var indices = centerTile + offset;
            var tileRef = _maps.GetTileRef(gridUid, grid, indices);
            if (tileRef.Tile.IsEmpty)
                continue;

            var currentDef = (ContentTileDefinition)_tileDef[tileRef.Tile.TypeId];
            if (currentDef.ID != targetTileId)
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
