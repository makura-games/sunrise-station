using Content.Shared._Sunrise.ClockworkCult;
using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared.Popups;

namespace Content.Server._Sunrise.ClockworkCult.Mobs;

public sealed partial class CogscarabSystem
{
    private void InitializeRechargeGuidance()
    {
        SubscribeLocalEvent<CogscarabComponent, CogscarabFindBeaconActionEvent>(OnFindBeaconAction);
    }

    private void OnFindBeaconAction(Entity<CogscarabComponent> ent, ref CogscarabFindBeaconActionEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = TryToggleRechargeGuidance(ent.AsNullable());
    }

    public bool CanStartRechargeGuidance(Entity<CogscarabComponent?> ent, bool quiet = false)
    {
        return Resolve(ent, ref ent.Comp, false) && !TerminatingOrDeleted(ent.Owner) &&
            !EntityManager.IsQueuedForDeletion(ent.Owner) && _mobState.IsAlive(ent.Owner);
    }

    public bool TryToggleRechargeGuidance(Entity<CogscarabComponent?> ent)
    {
        if (!CanStartRechargeGuidance(ent) || !Resolve(ent, ref ent.Comp, false))
            return false;

        if (HasComp<CogscarabRechargeGuidanceComponent>(ent.Owner))
        {
            RemComp<CogscarabRechargeGuidanceComponent>(ent.Owner);
            _actions.SetToggled(ent.Comp.RechargeGuidanceAction, false);
            _popup.PopupEntity(Loc.GetString("clockwork-cogscarab-recharge-stopped"), ent.Owner, ent.Owner);
        }
        else
            DoStartRechargeGuidance((ent.Owner, ent.Comp), false);
        return true;
    }

    /// <summary>
    /// Включает бессрочный личный поиск. Автоматическое включение сопровождается предупреждением.
    /// </summary>
    public bool TryStartRechargeGuidance(Entity<CogscarabComponent?> ent, bool automatic = false)
    {
        if (!CanStartRechargeGuidance(ent) || !Resolve(ent, ref ent.Comp, false))
            return false;

        DoStartRechargeGuidance((ent.Owner, ent.Comp), automatic);
        return true;
    }

    private void DoStartRechargeGuidance(Entity<CogscarabComponent> ent, bool automatic)
    {
        var guidance = EnsureComp<CogscarabRechargeGuidanceComponent>(ent.Owner);
        _actions.SetToggled(ent.Comp.RechargeGuidanceAction, true);
        guidance.NextUpdate = _timing.CurTime;
        UpdateRechargeTarget(ent, guidance);
        Dirty(ent.Owner, guidance);

        var found = guidance.Beacon != null;
        var key = automatic
            ? (found ? "clockwork-cogscarab-windup-warning-low" : "clockwork-cogscarab-recharge-low-no-beacon")
            : (found ? "clockwork-cogscarab-recharge-started" : "clockwork-cogscarab-recharge-no-beacon");
        _popup.PopupEntity(Loc.GetString(key), ent.Owner, ent.Owner,
            automatic ? PopupType.MediumCaution : PopupType.Small);
    }

    /// <summary>
    /// Единая проверка фактической зарядки и индикации прибытия: используется тот же пространственный запрос.
    /// </summary>
    private bool IsNearRechargeBeacon(Entity<CogscarabComponent> ent)
    {
        _beaconLookupBuffer.Clear();
        _lookup.GetEntitiesInRange(Transform(ent.Owner).Coordinates, ent.Comp.BeaconRange, _beaconLookupBuffer);
        foreach (var candidate in _beaconLookupBuffer)
        {
            if (!_beaconPolicy.IsActiveBeacon(candidate.Owner))
                continue;
            return true;
        }
        return false;
    }

    private void UpdateRechargeGuidance()
    {
        var query = EntityQueryEnumerator<CogscarabRechargeGuidanceComponent, CogscarabComponent>();
        while (query.MoveNext(out var uid, out var guidance, out var scarab))
        {
            if (Paused(uid))
                continue;
            if (!CanStartRechargeGuidance((uid, scarab)))
            {
                _actions.SetToggled(scarab.RechargeGuidanceAction, false);
                RemCompDeferred<CogscarabRechargeGuidanceComponent>(uid);
                continue;
            }
            if (_timing.CurTime < guidance.NextUpdate)
                continue;
            guidance.NextUpdate = _timing.CurTime + Content.Shared._Sunrise.ClockworkCult.ClockworkGuidance.UpdateInterval;
            UpdateRechargeTarget((uid, scarab), guidance);
            Dirty(uid, guidance);
        }
    }

    private void UpdateRechargeTarget(Entity<CogscarabComponent> ent, CogscarabRechargeGuidanceComponent guidance)
    {
        var mapId = Transform(ent.Owner).MapID;
        guidance.State = ClockworkRitualGuidanceState.Unavailable;

        guidance.Beacon = null;
        var position = _transform.GetWorldPosition(ent.Owner);
        var nearest = float.PositiveInfinity;
        var beacons = EntityQueryEnumerator<HeraldsBeaconComponent, TransformComponent>();
        while (beacons.MoveNext(out var uid, out _, out var xform))
        {
            if (xform.MapID != mapId || !_beaconPolicy.IsActiveBeacon(uid))
                continue;
            var distance = (_transform.GetWorldPosition(uid) - position).LengthSquared();
            if (distance >= nearest)
                continue;
            nearest = distance;
            guidance.Beacon = uid;
        }

        if (guidance.Beacon is not { } target)
            return;
        guidance.Target = _transform.GetMapCoordinates(target);
        guidance.State = IsNearRechargeBeacon(ent)
            ? ClockworkRitualGuidanceState.InsideZone
            : ClockworkRitualGuidanceState.Tracking;
    }
}
