using Content.Server._Sunrise.ClockworkCult.GameRule;
using Content.Server._Sunrise.AreaEffects;
using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared._Sunrise.Disguise;
using Content.Shared.Destructible;
using Robust.Server.Audio;
using Robust.Shared.Timing;

namespace Content.Server._Sunrise.ClockworkCult.Structures;

/// <summary>
/// Управляет генерацией энергии, лечением и очищением культистов, визуальным состоянием
/// и уведомлениями о разрушении Маяка Вестника.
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
        var beaconQuery = EntityQueryEnumerator<HeraldsBeaconComponent>();
        while (beaconQuery.MoveNext(out var uid, out var beacon))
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

            _areaEffects.TryPulse((uid, null));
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
