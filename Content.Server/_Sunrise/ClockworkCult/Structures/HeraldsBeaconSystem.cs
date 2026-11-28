using Content.Server._Sunrise.ClockworkCult.GameRule;
using Content.Server._Sunrise.WorldConversion;
using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared._Sunrise.Disguise;
using Content.Shared.Body.Components;
using Content.Shared.Body.Systems;
using Content.Shared.Humanoid;
using Content.Shared.Silicons.Borgs.Components;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.Components.SolutionManager;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Damage;
using Content.Shared.Damage.Systems;
using Content.Shared.Maps;
using Robust.Server.Audio;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._Sunrise.ClockworkCult.Structures;

/// <summary>
/// Управляет логикой Маяка Вестника: генерацией энергии культа, аурой исцеления культистов,
/// очищением от святой воды, обращением полов и визуальным состоянием.
/// </summary>
public sealed partial class HeraldsBeaconSystem : EntitySystem
{
    [Dependency] private ClockworkAuraSystem _aura = default!;
    [Dependency] private ClockworkConstructionPolicySystem _policy = default!;
    [Dependency] private BloodstreamSystem _bloodstream = default!;
    [Dependency] private ClockworkPowerPulseSystem _powerPulse = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private AudioSystem _audio = default!;
    [Dependency] private DamageableSystem _damageable = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private SharedSolutionContainerSystem _solutionContainer = default!;
    [Dependency] private DisguiseSystem _disguise = default!;
    [Dependency] private ClockworkCultRuleSystem _ruleSystem = default!;
    [Dependency] private WorldConversionSystem _worldConversion = default!;

    [Dependency] private EntityQuery<TransformComponent> _xformQuery = default!;
    [Dependency] private EntityQuery<BloodstreamComponent> _bloodstreamQuery = default!;
    [Dependency] private EntityQuery<SolutionManagerComponent> _solutionManagerQuery = default!;

    private readonly HashSet<EntityUid> _auraTargets = new();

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
            if (Paused(uid) || !_policy.IsActiveBeacon(uid))
                continue;

            if (curTime < beacon.NextPulse)
                continue;

            beacon.NextPulse = curTime + beacon.PulseInterval;

            _powerPulse.QueuePower(beacon.PowerPerPulse);

            if (beacon.PulseSound != null)
                _audio.PlayPvs(beacon.PulseSound, uid);

            HealAndPurgeNearbyCultists(xform.Coordinates, beacon);

            if (_random.Prob(beacon.TileConversionChance))
            {
                _worldConversion.TryConvertNeighborFloor(
                    xform.Coordinates,
                    beacon.ConversionMap,
                    beacon.TileConversionRadius,
                    playEffect: true,
                    targetTileOverride: beacon.TargetTileId);
            }
        }
    }

    private void HealAndPurgeNearbyCultists(EntityCoordinates center, HeraldsBeaconComponent beacon)
    {
        var healDamage = beacon.HealAmount.GetTotal() > 0 ? -beacon.HealAmount : null;

        _aura.CollectTargets(center, beacon.Range, _auraTargets);
        foreach (var cultistUid in _auraTargets)
        {
            if (!HasComp<ClockworkCultistComponent>(cultistUid) && !HasComp<ClockworkAnimalComponent>(cultistUid))
                continue;

            PurgeHolyWater(cultistUid, beacon.HolyWaterReagent);

            if (HasComp<ClockworkAnimalComponent>(cultistUid))
                _aura.HealDamage(cultistUid, 8, 0, allTypes: true);
            else if (HasComp<BorgChassisComponent>(cultistUid))
                _aura.HealDamage(cultistUid, 5, 5);
            else if (healDamage != null)
                _aura.HealDamage(cultistUid, beacon.HealAmount.DamageDict.GetValueOrDefault("Blunt").Float(),
                    beacon.HealAmount.DamageDict.GetValueOrDefault("Heat").Float());

            if (HasComp<HumanoidProfileComponent>(cultistUid))
                _bloodstream.TryModifyBloodLevel(cultistUid, 10);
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

    /// <summary>
    /// Конвертирует тайл под маяком (0, 0), если он ещё не целевой, либо случайный тайл в пределах радиуса через <see cref="WorldConversionSystem"/>.
    /// </summary>
    public bool TryConvertNeighborFloor(EntityCoordinates center, ProtoId<ContentTileDefinition> targetTileId, int radius = 5)
    {
        return _worldConversion.TryConvertNeighborFloor(
            center,
            "ClockworkWorldConversion",
            radius,
            playEffect: true,
            targetTileOverride: targetTileId);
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
