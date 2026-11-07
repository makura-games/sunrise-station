using Content.Server._Sunrise.ClockworkCult.GameRule;
using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared._Sunrise.Disguise;
using Content.Shared.Damage.Systems;
using Content.Shared.Maps;
using Robust.Server.Audio;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._Sunrise.ClockworkCult.Structures;

/// <summary>
/// Handles Herald's Beacon logic: power generation, cultist healing aura, scarab wind-up, and floor conversion.
/// </summary>
public sealed partial class HeraldsBeaconSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private AudioSystem _audio = default!;
    [Dependency] private DamageableSystem _damageable = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedMapSystem _maps = default!;
    [Dependency] private ITileDefinitionManager _tileDef = default!;
    [Dependency] private DisguiseSystem _disguise = default!;
    [Dependency] private ClockworkCultRuleSystem _ruleSystem = default!;

    private float _updateTimer = 0f;

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        _updateTimer += frameTime;
        if (_updateTimer < 1.0f)
            return;

        _updateTimer = 0f;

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

            HealNearbyCultists(xform.Coordinates, beacon);
            WindUpNearbyScarabs(xform.Coordinates, beacon);

            if (_random.Prob(beacon.TileConversionChance))
            {
                TryConvertNeighborFloor(xform.Coordinates, beacon.TargetTileId);
            }
        }
    }

    private void HealNearbyCultists(EntityCoordinates center, HeraldsBeaconComponent beacon)
    {
        if (beacon.HealAmount.GetTotal() <= 0)
            return;

        var cultists = EntityQueryEnumerator<ClockworkCultistComponent, TransformComponent>();
        while (cultists.MoveNext(out var cultistUid, out _, out var cultistXform))
        {
            if (cultistXform.Coordinates.InRange(EntityManager, center, beacon.Range))
            {
                _damageable.TryChangeDamage(cultistUid, -beacon.HealAmount, true);
            }
        }
    }

    private void WindUpNearbyScarabs(EntityCoordinates center, HeraldsBeaconComponent beacon)
    {
        var scarabs = EntityQueryEnumerator<CogscarabComponent, TransformComponent>();
        while (scarabs.MoveNext(out _, out var scarab, out var scarabXform))
        {
            if (scarabXform.Coordinates.InRange(EntityManager, center, beacon.ScarabRange))
            {
                scarab.WindUpSeconds = beacon.ScarabWindUpSeconds;
                scarab.WindUpRemaining = TimeSpan.FromSeconds(beacon.ScarabWindUpSeconds);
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
}
