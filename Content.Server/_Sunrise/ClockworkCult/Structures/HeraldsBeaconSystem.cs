using System.Numerics;
using Content.Server._Sunrise.AreaEffects;
using Content.Server._Sunrise.ClockworkCult.GameRule;
using Content.Server.Power.Components;
using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared._Sunrise.Disguise;
using Content.Shared.Destructible;
using Content.Shared.GameTicking;
using Content.Shared.Power.EntitySystems;
using Content.Shared.PowerCell;
using Content.Shared.PowerCell.Components;
using Content.Shared.Silicons.Borgs.Components;
using Robust.Server.Audio;
using Robust.Shared.Map;
using Robust.Shared.Timing;

namespace Content.Server._Sunrise.ClockworkCult.Structures;

/// <summary>
/// Управляет генерацией энергии, лечением и очищением культистов, подзарядкой обращённых боргов,
/// резервным питанием шлюзов культа, визуальным состоянием и уведомлениями о разрушении Маяка Вестника.
/// </summary>
public sealed partial class HeraldsBeaconSystem : EntitySystem
{
    [Dependency] private AreaEffectSystem _areaEffects = default!;
    [Dependency] private ClockworkConstructionPolicySystem _policy = default!;
    [Dependency] private ClockworkPowerPulseSystem _powerPulse = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private AudioSystem _audio = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private ClockworkCultRuleSystem _ruleSystem = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private PowerCellSystem _powerCell = default!;
    [Dependency] private SharedBatterySystem _battery = default!;
    [Dependency] private SharedPowerReceiverSystem _powerReceiver = default!;

    [Dependency] private EntityQuery<ClockworkCultistComponent> _cultistQuery = default!;
    [Dependency] private EntityQuery<CogscarabComponent> _scarabQuery = default!;
    [Dependency] private EntityQuery<PowerCellSlotComponent> _powerCellSlotQuery = default!;
    [Dependency] private EntityQuery<TransformComponent> _xformQuery = default!;

    private readonly HashSet<Entity<BorgChassisComponent>> _borgLookupBuffer = new();
    private readonly List<(MapCoordinates Coords, float RadiusSq)> _activeBeaconPowers = new();

    private TimeSpan _nextAirlockPowerUpdate = TimeSpan.Zero;
    private static readonly TimeSpan AirlockPowerUpdateInterval = TimeSpan.FromSeconds(1);

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<HeraldsBeaconComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<HeraldsBeaconComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<HeraldsBeaconComponent, AnchorStateChangedEvent>(OnAnchorChanged);
        SubscribeLocalEvent<HeraldsBeaconComponent, DisguiseStateChangedEvent>(OnDisguiseChanged);
        SubscribeLocalEvent<HeraldsBeaconComponent, DestructionEventArgs>(OnDestruction);
        SubscribeLocalEvent<ClockworkAirlockComponent, ComponentStartup>(OnAirlockStartup);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnRoundRestart);
    }

    private void OnRoundRestart(RoundRestartCleanupEvent ev)
    {
        _nextAirlockPowerUpdate = TimeSpan.Zero;
    }

    private void OnAirlockStartup(Entity<ClockworkAirlockComponent> ent, ref ComponentStartup args)
    {
        _nextAirlockPowerUpdate = TimeSpan.Zero;
    }

    private void OnStartup(Entity<HeraldsBeaconComponent> ent, ref ComponentStartup args)
    {
        UpdateVisualState(ent.Owner, _policy.IsActiveBeacon(ent.Owner));
        _nextAirlockPowerUpdate = TimeSpan.Zero;
    }

    private void OnShutdown(Entity<HeraldsBeaconComponent> ent, ref ComponentShutdown args)
    {
        _nextAirlockPowerUpdate = TimeSpan.Zero;
    }

    private void OnAnchorChanged(Entity<HeraldsBeaconComponent> ent, ref AnchorStateChangedEvent args)
    {
        UpdateVisualState(ent.Owner, _policy.IsActiveBeacon(ent.Owner));
        _nextAirlockPowerUpdate = TimeSpan.Zero;
    }

    private void OnDisguiseChanged(Entity<HeraldsBeaconComponent> ent, ref DisguiseStateChangedEvent args)
    {
        UpdateVisualState(ent.Owner, _policy.IsActiveBeacon(ent.Owner));
        _nextAirlockPowerUpdate = TimeSpan.Zero;
    }

    private void OnDestruction(Entity<HeraldsBeaconComponent> ent, ref DestructionEventArgs args)
    {
        _nextAirlockPowerUpdate = TimeSpan.Zero;
        _ruleSystem.NotifyCultists(Loc.GetString("clockwork-beacon-destroyed",
            ("area", _policy.GetAreaName(Transform(ent.Owner).Coordinates))));
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var rule = _ruleSystem.GetRule();
        var curTime = _timing.CurTime;
        var shouldUpdateAirlocks = curTime >= _nextAirlockPowerUpdate;
        if (shouldUpdateAirlocks)
        {
            _nextAirlockPowerUpdate = curTime + AirlockPowerUpdateInterval;
            _activeBeaconPowers.Clear();
        }

        var beaconQuery = EntityQueryEnumerator<HeraldsBeaconComponent>();
        while (beaconQuery.MoveNext(out var uid, out var beacon))
        {
            var active = _policy.IsActiveBeacon(uid);
            UpdateVisualState(uid, active);
            if (Paused(uid) || !active)
                continue;

            if (shouldUpdateAirlocks && beacon.AirlockPowerRadius > 0f && _xformQuery.TryGetComponent(uid, out var beaconXform))
            {
                var beaconCoords = _transform.GetMapCoordinates(uid, beaconXform);
                if (beaconCoords.MapId != MapId.Nullspace)
                    _activeBeaconPowers.Add((beaconCoords, beacon.AirlockPowerRadius * beacon.AirlockPowerRadius));
            }

            if (rule == null)
                continue;

            if (curTime >= beacon.NextPulse)
            {
                beacon.NextPulse = curTime + beacon.PulseInterval;
                _powerPulse.QueuePower(beacon.PowerPerPulse, uid);
            }

            if (curTime < beacon.NextHealPulse)
                continue;

            beacon.NextHealPulse = curTime + beacon.HealInterval;
            if (beacon.PulseSound != null)
                _audio.PlayPvs(beacon.PulseSound, uid);

            _areaEffects.TryPulse((uid, null));
            RechargeNearbyClockworkBorgs(uid, beacon);
        }

        if (shouldUpdateAirlocks)
            UpdateClockworkAirlockPower();
    }

    private void RechargeNearbyClockworkBorgs(EntityUid beaconUid, HeraldsBeaconComponent beacon)
    {
        if (beacon.BorgChargeRadius <= 0f || beacon.BorgChargePerPulse <= 0f)
            return;

        if (!_xformQuery.TryGetComponent(beaconUid, out var xform))
            return;

        var coords = _transform.GetMapCoordinates(beaconUid, xform);
        if (coords.MapId == MapId.Nullspace)
            return;

        _borgLookupBuffer.Clear();
        _lookup.GetEntitiesInRange(coords, beacon.BorgChargeRadius, _borgLookupBuffer);

        foreach (var borg in _borgLookupBuffer)
        {
            if (!_cultistQuery.HasComp(borg.Owner) || _scarabQuery.HasComp(borg.Owner))
                continue;

            if (!_powerCellSlotQuery.TryGetComponent(borg.Owner, out var slot))
                continue;

            if (_powerCell.TryGetBatteryFromSlot((borg.Owner, slot), out var battery))
                _battery.ChangeCharge(battery.Value.AsNullable(), beacon.BorgChargePerPulse);
        }
    }

    private void UpdateClockworkAirlockPower()
    {
        var airlockQuery = EntityQueryEnumerator<ClockworkAirlockComponent, ApcPowerReceiverComponent, TransformComponent>();
        while (airlockQuery.MoveNext(out var doorUid, out var airlock, out var receiver, out var xform))
        {
            var poweredByBeacon = false;
            if (_activeBeaconPowers.Count > 0)
            {
                var doorCoords = _transform.GetMapCoordinates(doorUid, xform);
                if (doorCoords.MapId != MapId.Nullspace)
                {
                    foreach (var (beaconCoords, radiusSq) in _activeBeaconPowers)
                    {
                        if (beaconCoords.MapId != doorCoords.MapId)
                            continue;

                        if (Vector2.DistanceSquared(doorCoords.Position, beaconCoords.Position) <= radiusSq)
                        {
                            poweredByBeacon = true;
                            break;
                        }
                    }
                }
            }

            if (poweredByBeacon == airlock.BeaconPowered)
                continue;

            airlock.BeaconPowered = poweredByBeacon;
            _powerReceiver.SetNeedsPower(doorUid, !poweredByBeacon, receiver);
        }
    }

    private void UpdateVisualState(EntityUid uid, bool active)
    {
        _appearance.SetData(
            uid,
            HeraldsBeaconVisuals.State,
            active ? HeraldsBeaconVisualState.On : HeraldsBeaconVisualState.Off);
    }
}
