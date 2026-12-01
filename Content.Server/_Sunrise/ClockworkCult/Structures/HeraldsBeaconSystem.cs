using Content.Server._Sunrise.ClockworkCult.GameRule;
using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared._Sunrise.Disguise;
using Content.Shared.Body.Components;
using Content.Shared.Body.Systems;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.Components.SolutionManager;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.Destructible;
using Content.Shared.Humanoid;
using Content.Shared.Popups;
using Content.Shared.Silicons.Borgs.Components;
using Robust.Server.Audio;
using Robust.Shared.Map;
using Robust.Shared.Timing;

namespace Content.Server._Sunrise.ClockworkCult.Structures;

/// <summary>
/// Управляет генерацией энергии, лечением и очищением культистов, визуальным состоянием
/// и уведомлениями о разрушении Маяка Вестника.
/// </summary>
public sealed partial class HeraldsBeaconSystem : EntitySystem
{
    [Dependency] private ClockworkAuraSystem _aura = default!;
    [Dependency] private ClockworkConstructionPolicySystem _policy = default!;
    [Dependency] private BloodstreamSystem _bloodstream = default!;
    [Dependency] private DamageableSystem _damage = default!;
    [Dependency] private ClockworkPowerPulseSystem _powerPulse = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private AudioSystem _audio = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedSolutionContainerSystem _solutionContainer = default!;
    [Dependency] private ClockworkCultRuleSystem _ruleSystem = default!;

    [Dependency] private EntityQuery<BloodstreamComponent> _bloodstreamQuery = default!;
    [Dependency] private EntityQuery<SolutionManagerComponent> _solutionManagerQuery = default!;
    [Dependency] private EntityQuery<DamageableComponent> _damageableQuery = default!;

    private readonly HashSet<EntityUid> _auraTargets = new();

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<HeraldsBeaconComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<HeraldsBeaconComponent, AnchorStateChangedEvent>(OnAnchorChanged);
        SubscribeLocalEvent<HeraldsBeaconComponent, DisguiseStateChangedEvent>(OnDisguiseChanged);
        SubscribeLocalEvent<HeraldsBeaconComponent, DestructionEventArgs>(OnDestruction);
    }

    private void OnStartup(Entity<HeraldsBeaconComponent> ent, ref ComponentStartup args)
    {
        UpdateVisualState(ent.Owner, _policy.IsActiveBeacon(ent.Owner));
    }

    private void OnAnchorChanged(Entity<HeraldsBeaconComponent> ent, ref AnchorStateChangedEvent args)
    {
        UpdateVisualState(ent.Owner, _policy.IsActiveBeacon(ent.Owner));
    }

    private void OnDisguiseChanged(Entity<HeraldsBeaconComponent> ent, ref DisguiseStateChangedEvent args)
    {
        UpdateVisualState(ent.Owner, _policy.IsActiveBeacon(ent.Owner));
    }

    private void OnDestruction(Entity<HeraldsBeaconComponent> ent, ref DestructionEventArgs args)
    {
        _ruleSystem.NotifyCultists(Loc.GetString("clockwork-beacon-destroyed",
            ("area", _policy.GetAreaName(Transform(ent.Owner).Coordinates))));
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var rule = _ruleSystem.GetRule();
        var curTime = _timing.CurTime;
        var beaconQuery = EntityQueryEnumerator<HeraldsBeaconComponent, TransformComponent>();
        while (beaconQuery.MoveNext(out var uid, out var beacon, out var xform))
        {
            var active = _policy.IsActiveBeacon(uid);
            UpdateVisualState(uid, active);
            if (rule == null || Paused(uid) || !active)
                continue;

            if (curTime >= beacon.NextPulse)
            {
                beacon.NextPulse = curTime + beacon.PulseInterval;
                _powerPulse.QueuePower(beacon.PowerPerPulse);
            }

            if (curTime < beacon.NextHealPulse)
                continue;

            beacon.NextHealPulse = curTime + beacon.HealInterval;
            if (beacon.PulseSound != null)
                _audio.PlayPvs(beacon.PulseSound, uid);

            HealAndPurgeNearbyCultists(xform.Coordinates, beacon);
        }
    }

    private void HealAndPurgeNearbyCultists(EntityCoordinates center, HeraldsBeaconComponent beacon)
    {
        _aura.CollectTargets(center, beacon.Range, _auraTargets);
        foreach (var cultistUid in _auraTargets)
        {
            if (!HasComp<ClockworkCultistComponent>(cultistUid) && !HasComp<ClockworkAnimalComponent>(cultistUid))
                continue;

            PurgeHolyWater(cultistUid, beacon.HolyWaterReagent);

            if (HasComp<HumanoidProfileComponent>(cultistUid) &&
                _damageableQuery.TryGetComponent(cultistUid, out var damageable) &&
                _damage.GetPositiveDamage((cultistUid, damageable)).GetTotal() > 0 &&
                _bloodstreamQuery.TryGetComponent(cultistUid, out var bloodstream) &&
                _bloodstream.GetBloodLevel((cultistUid, bloodstream)) < 1f)
            {
                _bloodstream.TryRegulateBloodLevel((cultistUid, bloodstream), beacon.BloodRestoreAmount);
            }

            if (HasComp<ClockworkAnimalComponent>(cultistUid))
                _aura.HealDamage(cultistUid, beacon.AnimalHeal, 0, allTypes: true);
            else if (HasComp<BorgChassisComponent>(cultistUid))
                _aura.HealDamage(cultistUid, beacon.BorgBruteHeal, beacon.BorgBurnHeal);
            else
                _aura.HealDamage(cultistUid, beacon.HumanBruteHeal, beacon.HumanBurnHeal);
        }
    }

    private void PurgeHolyWater(EntityUid target, string reagentId)
    {
        var removed = false;
        if (_bloodstreamQuery.TryGetComponent(target, out var bloodstream))
        {
            removed |= TryRemoveReagent(bloodstream.BloodSolution, reagentId);
            removed |= TryRemoveReagent(bloodstream.TemporarySolution, reagentId);
            removed |= TryRemoveReagent(bloodstream.MetabolitesSolution, reagentId);
        }

        if (_solutionManagerQuery.TryGetComponent(target, out var manager))
        {
            foreach (var (_, soln) in _solutionContainer.EnumerateSolutions((target, manager)))
                removed |= TryRemoveReagent(soln, reagentId);
        }

        if (removed)
            _popup.PopupEntity(Loc.GetString("clockwork-beacon-holy-water-purged"), target, target);
    }

    private bool TryRemoveReagent(Entity<SolutionComponent>? soln, string reagentId)
    {
        if (soln == null)
            return false;

        var qty = soln.Value.Comp.Solution.GetTotalPrototypeQuantity(reagentId);
        if (qty <= 0)
            return false;

        _solutionContainer.RemoveReagent(soln.Value, reagentId, qty);
        return true;
    }

    private void UpdateVisualState(EntityUid uid, bool active)
    {
        _appearance.SetData(
            uid,
            HeraldsBeaconVisuals.State,
            active ? HeraldsBeaconVisualState.On : HeraldsBeaconVisualState.Off);
    }
}
