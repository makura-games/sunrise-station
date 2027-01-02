using Content.Shared._Sunrise.Antags.Abductor;
using Robust.Shared.GameStates;
using Robust.Shared.Player;

namespace Content.Server._Sunrise.Antags.Abductor;

public sealed partial class AbductorSystem
{
    [Dependency] private SharedPvsOverrideSystem _gizmoPvs = default!;

    private void OnEyeSelectAppearance(AbductorSelectAppearanceActionEvent args)
    {
        if (args.Handled)
            return;

        if (TryOpenAgentDisguises(args.Performer))
        {
            args.Handled = true;
            return;
        }

        if (!IsUsersObservationEye(_mover.GetEffectiveMover(args.Performer), args.Performer)
            || !TryFindEyeGizmo(args.Performer, out var gizmo))
            return;

        if (TryOpenGizmoDisguises(gizmo, args.Performer))
            args.Handled = true;
    }

    private bool TryGetAgentGizmoAndVest(EntityUid user, out Entity<AbductorGizmoComponent> gizmo, out Entity<AbductorVestComponent> vest)
    {
        gizmo = default;
        vest = default;
        if (!TryComp<AbductorAgentComponent>(user, out var agent)
            || agent.Scientist is not { } scientist
            || !TryComp<AbductorScientistComponent>(scientist, out var scientistComp)
            || scientistComp.Agent != user
            || !TryFindAccessibleGizmo(scientist, out gizmo)
            || !_inv.TryGetSlotEntity(user, "outerClothing", out var armor)
            || !TryComp<AbductorVestComponent>(armor, out var vestComp))
            return false;

        vest = (armor.Value, vestComp);
        return true;
    }

    private bool TryOpenAgentDisguises(EntityUid user)
    {
        if (!TryGetAgentGizmoAndVest(user, out var gizmo, out var vest)
            || !TryComp<ActorComponent>(user, out var actor))
            return false;

        if (gizmo.Comp.ScannedAppearances.Count == 0)
        {
            _popup.PopupEntity(Loc.GetString("abductor-gizmo-no-disguises-or-vest"), user, user);
            return false;
        }

        foreach (var snapshot in gizmo.Comp.ScannedAppearances)
            _gizmoPvs.AddSessionOverride(snapshot, actor.PlayerSession);

        UpdateGizmoDisguisesUi(gizmo, user, vest.Owner);
        vest.Comp.AppearanceMenuSource = gizmo.Owner;
        if (_uiSystem.TryOpenUi(vest.Owner, AbductorGizmoUiKey.Disguises, user))
            return true;

        vest.Comp.AppearanceMenuSource = null;
        RemoveGizmoPvsOverrides(gizmo, actor.PlayerSession);
        return false;
    }

    private void OnVestAppearanceSelected(Entity<AbductorVestComponent> vest, ref AbductorSelectAppearanceMessage args)
    {
        if (TryGetAgentGizmoAndVest(args.Actor, out var gizmo, out var equipped) && equipped.Owner == vest.Owner
            && TryGetEntity(args.Appearance, out var appearance))
            TrySelectGizmoAppearance(gizmo, appearance.Value, args.Actor);
    }

    private void OnVestDisguisesClosed(Entity<AbductorVestComponent> vest, ref BoundUIClosedEvent args)
    {
        if (TryComp<AbductorGizmoComponent>(vest.Comp.AppearanceMenuSource, out var gizmo)
            && TryComp<ActorComponent>(args.Actor, out var actor))
            RemoveGizmoPvsOverrides((vest.Comp.AppearanceMenuSource.Value, gizmo), actor.PlayerSession);

        vest.Comp.AppearanceMenuSource = null;
    }

    private bool TryFindAccessibleGizmo(EntityUid user, out Entity<AbductorGizmoComponent> gizmo)
    {
        Entity<AbductorGizmoComponent>? best = null;
        foreach (var held in _hands.EnumerateHeld(user))
            ConsiderGizmo(held, ref best);

        if (_container.TryGetContainer(user, EyeGizmoContainer, out var container))
        {
            foreach (var item in container.ContainedEntities)
                ConsiderGizmo(item, ref best);
        }

        foreach (var slot in new[] { "pocket1", "pocket2" })
        {
            if (_inv.TryGetSlotEntity(user, slot, out var item))
                ConsiderGizmo(item.Value, ref best);
        }

        gizmo = best.GetValueOrDefault();
        return best.HasValue;
    }

    private bool IsGizmoAccessible(EntityUid user, EntityUid gizmo)
    {
        if (_hands.IsHolding(user, gizmo))
            return true;

        if (IsUsersObservationEye(_mover.GetEffectiveMover(user), user)
            && _container.TryGetContainer(user, EyeGizmoContainer, out var container)
            && container.Contains(gizmo))
            return true;

        return (_inv.TryGetSlotEntity(user, "pocket1", out var first) && first == gizmo)
            || (_inv.TryGetSlotEntity(user, "pocket2", out var second) && second == gizmo);
    }

    private bool TryGetScientistVest(EntityUid user, out Entity<AbductorVestComponent> vest)
    {
        vest = default;
        if (!TryComp<AbductorScientistComponent>(user, out var scientist))
            return false;

        if (scientist.Agent is { } agent && _inv.TryGetSlotEntity(agent, "outerClothing", out var armor)
            && TryComp<AbductorVestComponent>(armor, out var wornVest))
        {
            vest = (armor.Value, wornVest);
            return true;
        }

        var consoles = EntityQueryEnumerator<AbductorConsoleComponent>();
        while (consoles.MoveNext(out var console))
        {
            if (console.Scientist != user || console.Armor is not { } linked || !TryGetEntity(linked, out var linkedArmor)
                || !TryComp<AbductorVestComponent>(linkedArmor, out var linkedVest))
                continue;

            vest = (linkedArmor.Value, linkedVest);
            return true;
        }

        return false;
    }

    private bool TryOpenGizmoDisguises(Entity<AbductorGizmoComponent> gizmo, EntityUid user)
    {
        if (!HasComp<AbductorScientistComponent>(user) || !IsGizmoAccessible(user, gizmo)
            || !TryComp<ActorComponent>(user, out var actor))
            return false;

        if (gizmo.Comp.ScannedAppearances.Count == 0 || !TryGetScientistVest(user, out _))
        {
            _popup.PopupEntity(Loc.GetString("abductor-gizmo-no-disguises-or-vest"), user, user);
            return false;
        }

        foreach (var snapshot in gizmo.Comp.ScannedAppearances)
            _gizmoPvs.AddSessionOverride(snapshot, actor.PlayerSession);

        UpdateGizmoDisguisesUi(gizmo, user);
        if (_uiSystem.TryOpenUi(gizmo.Owner, AbductorGizmoUiKey.Disguises, user))
            return true;

        RemoveGizmoPvsOverrides(gizmo, actor.PlayerSession);
        return false;
    }

    private void OnGizmoAppearanceSelected(Entity<AbductorGizmoComponent> gizmo, ref AbductorSelectAppearanceMessage args)
    {
        if (TryGetEntity(args.Appearance, out var appearance) && TrySelectGizmoAppearance(gizmo, appearance.Value, args.Actor))
            UpdateLinkedAbductorConsoles(args.Actor);
    }

    /// <summary>
    /// Возвращает снимок, выбранный для жилета, если он ещё существует.
    /// </summary>
    public EntityUid? GetVestSelectedAppearance(Entity<AbductorVestComponent> vest)
        => Exists(vest.Comp.SelectedAppearance) ? vest.Comp.SelectedAppearance : null;

    /// <summary>
    /// Назначает жилету связанного агента снимок из доступного учёному гизмо.
    /// </summary>
    public bool TrySelectGizmoAppearance(Entity<AbductorGizmoComponent> gizmo, EntityUid appearance, EntityUid user)
    {
        if (!gizmo.Comp.ScannedAppearances.Contains(appearance) || !Exists(appearance))
            return false;

        Entity<AbductorVestComponent> vest;
        if (HasComp<AbductorAgentComponent>(user))
        {
            if (!TryGetAgentGizmoAndVest(user, out var linkedGizmo, out vest) || linkedGizmo.Owner != gizmo.Owner)
                return false;
        }
        else if (!IsGizmoAccessible(user, gizmo) || !TryGetScientistVest(user, out vest))
            return false;

        vest.Comp.SelectedAppearance = appearance;
        vest.Comp.AppearanceSource = gizmo.Owner;
        if (HasComp<AbductorAgentComponent>(user)
            && TryComp<AbductorDisguisedComponent>(user, out var disguise)
            && disguise.SnapshotExpired && disguise.Vest == vest.Owner)
        {
            RemoveVestProjection(user, false);
            TryToggleVestProjection(vest, user);
        }
        _popup.PopupEntity(Loc.GetString("abductor-gizmo-appearance-selected", ("target", appearance)), user, user);
        if (TryComp<AbductorAgentComponent>(user, out var agent) && agent.Scientist is { } scientist)
            UpdateLinkedAbductorConsoles(scientist);
        return true;
    }

    private void OnGizmoDisguisesClosed(Entity<AbductorGizmoComponent> gizmo, ref BoundUIClosedEvent args)
    {
        if (TryComp<ActorComponent>(args.Actor, out var actor))
            RemoveGizmoPvsOverrides(gizmo, actor.PlayerSession);
    }

    private void RemoveGizmoPvsOverrides(Entity<AbductorGizmoComponent> gizmo, ICommonSession session)
    {
        foreach (var snapshot in gizmo.Comp.ScannedAppearances)
            _gizmoPvs.RemoveSessionOverride(snapshot, session);
    }

    private void UpdateGizmoDisguisesUi(Entity<AbductorGizmoComponent> gizmo, EntityUid user, EntityUid? uiOwner = null)
    {
        var entries = new List<AbductorAppearanceEntry>();
        foreach (var snapshot in gizmo.Comp.ScannedAppearances)
        {
            if (Exists(snapshot))
                entries.Add(new AbductorAppearanceEntry(GetNetEntity(snapshot), Name(snapshot)));
        }

        NetEntity? selected = null;
        if ((TryGetScientistVest(user, out var vest) || TryGetAgentGizmoAndVest(user, out _, out vest))
            && vest.Comp.SelectedAppearance is { } current && Exists(current))
            selected = GetNetEntity(current);

        _uiSystem.SetUiState(uiOwner ?? gizmo.Owner, AbductorGizmoUiKey.Disguises, new AbductorGizmoDisguisesState(entries, selected));
    }

    private void UpdateLinkedAbductorConsoles(EntityUid scientist)
    {
        var consoles = EntityQueryEnumerator<AbductorConsoleComponent>();
        while (consoles.MoveNext(out var uid, out var console))
        {
            if (console.Scientist == scientist)
                UpdateGui(console.Target, (uid, console));
        }
    }

    private bool InvalidateGizmoAppearance(EntityUid appearance, bool allowGrace = false)
    {
        var delayed = false;
        var disguises = EntityQueryEnumerator<AbductorDisguisedComponent>();
        while (disguises.MoveNext(out var wearer, out var disguise))
        {
            if (disguise.Snapshot == appearance)
            {
                if (allowGrace)
                {
                    disguise.SnapshotExpired = true;
                    delayed = true;
                    _popup.PopupEntity(Loc.GetString("abductor-projection-expiring"), wearer, wearer);
                    Robust.Shared.Timing.Timer.Spawn(TimeSpan.FromSeconds(5), () =>
                    {
                        if (TryComp<AbductorDisguisedComponent>(wearer, out var current)
                            && current.Snapshot == appearance && current.SnapshotExpired)
                            RemoveVestProjection(wearer, true);
                        else if (Exists(appearance))
                            QueueDel(appearance);
                    });
                }
                else
                    RemoveVestProjection(wearer, false);
                break;
            }
        }

        var vests = EntityQueryEnumerator<AbductorVestComponent>();
        while (vests.MoveNext(out var vest))
        {
            if (vest.SelectedAppearance != appearance)
                continue;

            vest.SelectedAppearance = null;
            vest.AppearanceSource = null;
        }
        return delayed;
    }
}
