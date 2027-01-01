using Content.Server.NPC.Components;
using Content.Server.NPC.HTN;
using Content.Server.Station.Systems;
using Content.Server.Turrets;
using Content.Shared._Sunrise.Turrets;
using Content.Shared.Mobs.Systems;
using Content.Shared.Silicons.StationAi;
using Content.Shared.Turrets;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Events;
using Content.Shared.Weapons.Ranged.Systems;
using Content.Shared.Whitelist;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.Server._Sunrise.Turrets;

/// <summary>Применяет профили контроля к турелям и восстанавливает состояние после освобождения.</summary>
public sealed partial class TurretControlSystem : EntitySystem
{
    [Dependency] private SharedStationAiSystem _ai = default!;
    [Dependency] private StationSystem _station = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private DeployableTurretSystem _turrets = default!;
    [Dependency] private BatteryWeaponFireModesSystem _fireModes = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private HTNSystem _htn = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private EntityWhitelistSystem _whitelist = default!;
    [Dependency] private SharedTurretControlSystem _targeting = default!;

    private readonly List<ControllerScope> _controllers = new();
    private float _accumulator;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<TurretControlComponent, SelfBeforeGunShotEvent>(OnBeforeShot);
        SubscribeLocalEvent<TurretControlComponent, ComponentShutdown>(OnControlShutdown);
    }

    private void OnBeforeShot(Entity<TurretControlComponent> ent, ref SelfBeforeGunShotEvent args)
    {
        // План мог выбрать цель до изменения её принадлежности.
        if (TryComp<NPCRangedCombatComponent>(ent, out var combat) && !_targeting.IsValidTarget(ent, combat.Target))
            args.Cancel();
    }

    private void OnControlShutdown(Entity<TurretControlComponent> ent, ref ComponentShutdown args)
    {
        if (!TerminatingOrDeleted(ent) && TryComp<DeployableTurretComponent>(ent, out var turret) &&
            TryComp<BatteryWeaponFireModesComponent>(ent, out var modes))
            RestoreControl(ent, turret, modes);
    }

    /// <summary>Выбирает контроллеров и применяет только необходимые переходы между профилями.</summary>
    public void RefreshControl()
    {
        _controllers.Clear();
        var cores = EntityQueryEnumerator<StationAiTurretControllerComponent, StationAiCoreComponent, TransformComponent>();
        while (cores.MoveNext(out var uid, out var controller, out var core, out var xform))
        {
            var profile = _prototypes.Index(controller.Profile);
            if (TerminatingOrDeleted(uid) || !_ai.TryGetHeld((uid, core), out var brain) ||
                TerminatingOrDeleted(brain.Value) || _mobState.IsDead(brain.Value) ||
                !_whitelist.IsWhitelistPassOrNull(profile.ControllerWhitelist, brain.Value))
                continue;

            _controllers.Add(new ControllerScope(uid, profile, _station.GetOwningStation(uid), xform.MapID));
        }

        var turrets = EntityQueryEnumerator<StationAiTurretComponent, DeployableTurretComponent, BatteryWeaponFireModesComponent>();
        while (turrets.MoveNext(out var uid, out _, out var turret, out var modes))
        {
            if (TerminatingOrDeleted(uid))
                continue;

            TryComp<TurretControlComponent>(uid, out var control);
            var selected = SelectController(uid, control?.Controller);
            if (selected is { } controller)
                ApplyControl(uid, turret, modes, control, controller);
            else if (control != null)
                RemComp<TurretControlComponent>(uid);
        }
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        _accumulator -= frameTime;
        if (_accumulator > 0)
            return;

        _accumulator = 0.5f;
        RefreshControl();
    }

    private ControllerScope? SelectController(EntityUid turret, EntityUid? current)
    {
        var station = _station.GetOwningStation(turret);
        var map = Transform(turret).MapID;
        ControllerScope? selected = null;

        foreach (var controller in _controllers)
        {
            if (controller.Station != null ? controller.Station != station : controller.Map != map)
                continue;

            // Равный приоритет не отбирает контроль у действующего источника.
            if (selected == null || controller.Profile.Priority > selected.Value.Profile.Priority ||
                controller.Profile.Priority == selected.Value.Profile.Priority && controller.Core == current)
                selected = controller;
        }

        return selected;
    }

    private void ApplyControl(EntityUid uid, DeployableTurretComponent turret, BatteryWeaponFireModesComponent modes,
        TurretControlComponent? control, ControllerScope controller)
    {
        var changed = control == null || control.Controller != controller.Core || control.Profile != controller.Profile.ID;
        if (control == null)
        {
            control = AddComp<TurretControlComponent>(uid);
            control.PreviousEnabled = turret.Enabled;
            control.PreviousFireMode = modes.CurrentFireMode;
        }

        if (changed)
        {
            control.Controller = controller.Core;
            control.Profile = controller.Profile.ID;
            Dirty(uid, control);
            RestartTargeting(uid, false, turret);
            _appearance.SetData(uid, TurretControlVisuals.Style, controller.Profile.VisualStyle);
        }

        if (controller.Profile.FireMode is { } fireMode)
        {
            for (var i = 0; i < modes.FireModes.Count; i++)
            {
                if (modes.FireModes[i].Prototype != fireMode)
                    continue;

                if (modes.CurrentFireMode != i)
                    _fireModes.TrySetFireMode((uid, modes), i);
                break;
            }
        }

        _turrets.TrySetState((uid, turret), true);

        if (changed && turret.Enabled)
            RestartTargeting(uid, true, turret);
    }

    private void RestoreControl(Entity<TurretControlComponent> ent, DeployableTurretComponent turret,
        BatteryWeaponFireModesComponent modes)
    {
        _appearance.SetData(ent, TurretControlVisuals.Style, "None");
        _fireModes.TrySetFireMode((ent.Owner, modes), ent.Comp.PreviousFireMode);
        RestartTargeting(ent, false, turret);
        _turrets.TrySetState((ent.Owner, turret), ent.Comp.PreviousEnabled);

        if (turret.Enabled)
            RestartTargeting(ent, true, turret);
    }

    private void RestartTargeting(EntityUid uid, bool enabled, DeployableTurretComponent turret)
    {
        if (TryComp<HTNComponent>(uid, out var htn) && htn.Enabled != enabled)
            _htn.SetHTNEnabled((uid, htn), enabled, enabled ? turret.DeploymentLength : 0f);
    }

    private readonly record struct ControllerScope(EntityUid Core, TurretControlPrototype Profile, EntityUid? Station, MapId Map);
}
