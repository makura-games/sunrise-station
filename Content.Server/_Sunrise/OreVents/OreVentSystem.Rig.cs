using Content.Server._Sunrise.WaveDefense;
using Content.Shared._Sunrise.OreVents;
using Content.Shared.Construction.Components;
using Content.Shared.Examine;
using Content.Shared.Interaction;
using Content.Shared.Mobs;
using Content.Shared.Popups;
using Content.Shared.Power;

namespace Content.Server._Sunrise.OreVents;

public sealed partial class OreVentSystem
{
    // Машины, которые вскрывают жилы: прилетающий дрон и буровая, которую ставят игроки.

    private void InitializeRigs()
    {
        SubscribeLocalEvent<OreVentRigComponent, ActivateInWorldEvent>(OnRigActivate);
        SubscribeLocalEvent<OreVentRigComponent, ExaminedEvent>(OnRigExamined);
        SubscribeLocalEvent<OreVentRigComponent, MobStateChangedEvent>(OnRigStateChanged);
        SubscribeLocalEvent<OreVentRigComponent, PowerChangedEvent>(OnRigPowerChanged);
        SubscribeLocalEvent<OreVentRigComponent, UnanchorAttemptEvent>(OnRigUnanchorAttempt);
        SubscribeLocalEvent<OreVentRigComponent, WaveDefenseEndedEvent>(OnDefenseEnded);
    }

    private void OnRigActivate(Entity<OreVentRigComponent> ent, ref ActivateInWorldEvent args)
    {
        if (args.Handled || !args.Complex)
            return;

        args.Handled = true;

        if (GetVent(ent) is { } vent)
            TryWork(vent, ent, args.User);
        else
            Tell(Loc.GetString("sunrise-ore-vents-rig-no-vent"), ent, args.User);
    }

    private void OnRigExamined(Entity<OreVentRigComponent> ent, ref ExaminedEvent args)
    {
        if (!_threshold.TryGetDeadPercentage(ent, _damageable.GetTotalDamage(ent.Owner), out var damage))
            return;

        var integrity = 100 - (int) MathF.Round(damage.Value.Float() * 100f);
        args.PushMarkup(Loc.GetString("sunrise-ore-vents-rig-examine-integrity", ("percent", integrity)));
    }

    private void OnRigStateChanged(Entity<OreVentRigComponent> ent, ref MobStateChangedEvent args)
    {
        UpdateRigVisuals(ent);
    }

    private void OnRigPowerChanged(Entity<OreVentRigComponent> ent, ref PowerChangedEvent args)
    {
        if (ent.Comp.Vent == null)
            return;

        if (args.Powered)
        {
            ent.Comp.PowerDeadline = null;
            return;
        }

        ent.Comp.PowerDeadline = _timing.CurTime + ent.Comp.PowerGrace;
        _popup.PopupEntity(
            Loc.GetString("sunrise-ore-vents-rig-power-lost", ("seconds", (int) ent.Comp.PowerGrace.TotalSeconds)),
            ent,
            PopupType.LargeCaution);
    }

    private void OnRigUnanchorAttempt(Entity<OreVentRigComponent> ent, ref UnanchorAttemptEvent args)
    {
        if (ent.Comp.Vent == null)
            return;

        args.FailMessage = Loc.GetString("sunrise-ore-vents-busy");
        args.Cancel();
    }

    private void OnDefenseEnded(Entity<OreVentRigComponent> ent, ref WaveDefenseEndedEvent args)
    {
        var ventUid = ent.Comp.Vent;
        ent.Comp.Vent = null;
        ent.Comp.PowerDeadline = null;

        if (_ventQuery.TryComp(ventUid, out var vent) && !TerminatingOrDeleted(ventUid))
        {
            if (args.Success)
                Tap((ventUid.Value, vent), args.Defenders);
            else
                Close((ventUid.Value, vent));
        }

        // Машину могли удалить вместе со всей картой.
        if (TerminatingOrDeleted(ent))
            return;

        if (!args.Success)
            _popup.PopupCoordinates(
                Loc.GetString("sunrise-ore-vents-failed"),
                Transform(ent).Coordinates,
                PopupType.LargeCaution);

        if (ent.Comp.DepartEffect is { } effect)
            Spawn(effect, Transform(ent).Coordinates);

        if (args.Success || ent.Comp.DepartEffect != null)
            QueueDel(ent);
        else
            UpdateRigVisuals(ent);
    }

    private void UpdateRigs()
    {
        var rigs = EntityQueryEnumerator<OreVentRigComponent>();
        while (rigs.MoveNext(out var uid, out var rig))
        {
            if (_timing.CurTime >= rig.PowerDeadline)
                _waveDefense.Stop(uid, false);
        }
    }

    private string? GetRigObstacle(Entity<OreVentRigComponent> rig, EntityUid vent)
    {
        if (GetVent(rig)?.Owner != vent)
            return Loc.GetString("sunrise-ore-vents-rig-no-vent");

        if (_mobState.IsDead(rig))
            return Loc.GetString("sunrise-ore-vents-rig-broken");

        if (!_power.IsPowered(rig.Owner))
            return Loc.GetString("sunrise-ore-vents-rig-unpowered");

        return null;
    }

    /// <summary>
    /// Находит жилу, на которой закреплена машина.
    /// </summary>
    private Entity<OreVentComponent>? GetVent(EntityUid rig)
    {
        var xform = Transform(rig);
        if (!xform.Anchored || !_gridQuery.TryComp(xform.GridUid, out var grid))
            return null;

        foreach (var uid in _map.GetAnchoredEntities((xform.GridUid.Value, grid), xform.Coordinates))
        {
            if (_ventQuery.TryComp(uid, out var vent))
                return (uid, vent);
        }

        return null;
    }

    private void UpdateRigVisuals(Entity<OreVentRigComponent> ent)
    {
        var state = OreVentRigState.Idle;
        if (_mobState.IsDead(ent))
            state = OreVentRigState.Broken;
        else if (ent.Comp.Vent != null)
            state = OreVentRigState.Working;

        _appearance.SetData(ent, OreVentRigVisuals.State, state);
    }
}
