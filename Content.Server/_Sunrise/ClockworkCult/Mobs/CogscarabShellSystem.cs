using Content.Server.Administration.Managers;
using Content.Server.Ghost.Roles;
using Content.Server.Ghost.Roles.Components;
using Content.Server.Roles;
using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared.Ghost.Roles.Components;
using Content.Shared.Interaction.Events;
using Content.Shared.Mind;
using Content.Shared.Mind.Components;
using Content.Shared.Popups;
using Content.Shared.Roles;
using Content.Shared.Verbs;
using Robust.Server.Audio;
using Robust.Shared.Prototypes;

namespace Content.Server._Sunrise.ClockworkCult.Mobs;

public sealed partial class CogscarabShellSystem : EntitySystem
{
    [Dependency] private SharedMindSystem _mind = default!;
    [Dependency] private SharedRoleSystem _roles = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private AudioSystem _audio = default!;
    [Dependency] private ToggleableGhostRoleSystem _toggleableGhostRole = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private IAdminManager _admin = default!;

    [Dependency] private EntityQuery<ClockworkCultistComponent> _cultistQuery = default!;
    [Dependency] private EntityQuery<CogscarabFabricatorComponent> _fabricatorQuery = default!;
    [Dependency] private EntityQuery<CogscarabComponent> _scarabQuery = default!;
    [Dependency] private EntityQuery<ToggleableGhostRoleComponent> _toggleableQuery = default!;

    private static readonly EntProtoId MindRoleCultistPrototypeId = "MindRoleClockworkCultist";

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<CogscarabShellComponent, UseInHandEvent>(OnUseInHand, before: [typeof(ToggleableGhostRoleSystem)]);
        SubscribeLocalEvent<CogscarabShellComponent, MindAddedMessage>(OnMindAdded);
        SubscribeLocalEvent<CogscarabShellComponent, GetVerbsEvent<ActivationVerb>>(OnGetVerbs, after: [typeof(ToggleableGhostRoleSystem)]);
        SubscribeLocalEvent<CogscarabShellComponent, EntityTerminatingEvent>(OnTerminating);
    }

    private void OnTerminating(Entity<CogscarabShellComponent> ent, ref EntityTerminatingEvent args)
    {
        if (ent.Comp.Fabricator is { } fabUid && _fabricatorQuery.TryGetComponent(fabUid, out var fabComp))
            fabComp.ProducedEntities.Remove(ent.Owner);
    }

    private void OnGetVerbs(Entity<CogscarabShellComponent> ent, ref GetVerbsEvent<ActivationVerb> args)
    {
        if (_admin.IsAdmin(args.User) || (_cultistQuery.HasComp(args.User) && !_scarabQuery.HasComp(args.User)))
            return;

        if (!_toggleableQuery.TryGetComponent(ent.Owner, out var toggleable))
            return;

        var wipeText = Loc.GetString(toggleable.WipeVerbText);
        var stopText = Loc.GetString(toggleable.StopSearchVerbText);
        args.Verbs.RemoveWhere(v => v.Text == wipeText || v.Text == stopText);
    }

    private void OnUseInHand(Entity<CogscarabShellComponent> ent, ref UseInHandEvent args)
    {
        if (args.Handled)
            return;

        TryActivateShell(ent, args.User);
        // Блокируем стандартную активацию ToggleableGhostRoleSystem для не-культистов
        args.Handled = true;
    }

    public bool TryActivateShell(Entity<CogscarabShellComponent> shell, EntityUid user)
    {
        if (!CanActivateShell(shell, user))
            return false;

        DoActivateShell(shell, user);
        return true;
    }

    public bool CanActivateShell(Entity<CogscarabShellComponent> shell, EntityUid user, bool quiet = false)
    {
        if (!_cultistQuery.HasComp(user))
        {
            if (!quiet)
                _popup.PopupEntity(Loc.GetString("clockwork-cogscarab-shell-not-cultist"), shell.Owner, user, PopupType.SmallCaution);
            return false;
        }

        if (HasComp<GhostTakeoverAvailableComponent>(shell.Owner))
        {
            if (!quiet)
                _popup.PopupEntity(Loc.GetString("clockwork-cogscarab-shell-already-searching"), shell.Owner, user, PopupType.Medium);
            return false;
        }

        return true;
    }

    private void DoActivateShell(Entity<CogscarabShellComponent> shell, EntityUid user)
    {
        _toggleableGhostRole.ActivateGhostRole(shell.Owner);
        _appearance.SetData(shell.Owner, ToggleableGhostRoleVisuals.Status, ToggleableGhostRoleStatus.Searching);
        _popup.PopupEntity(Loc.GetString("clockwork-cogscarab-shell-booting"), shell.Owner, user);
    }

    private void OnMindAdded(Entity<CogscarabShellComponent> ent, ref MindAddedMessage args)
    {
        var coords = _transform.GetMoverCoordinates(ent.Owner);
        _mind.TryGetMind(ent.Owner, out var mindId, out _);

        var fabUid = ent.Comp.Fabricator;

        QueueDel(ent.Owner);

        var scarab = Spawn(ent.Comp.ScarabMobPrototype, coords);

        if (mindId != default)
        {
            _mind.TransferTo(mindId, scarab);
            if (!_roles.MindHasRole<ClockworkCultistRoleComponent>(mindId))
                _roles.MindAddRole(mindId, MindRoleCultistPrototypeId);
        }

        EnsureComp<ClockworkCultistComponent>(scarab);

        if (_scarabQuery.TryGetComponent(scarab, out var scarabComp))
        {
            scarabComp.Fabricator = fabUid;
            Dirty(scarab, scarabComp);
        }

        if (fabUid != null && _fabricatorQuery.TryGetComponent(fabUid.Value, out var fabComp))
        {
            fabComp.ProducedEntities.Remove(ent.Owner);
            fabComp.ProducedEntities.Add(scarab);
        }

        if (ent.Comp.BootSound != null)
            _audio.PlayPvs(ent.Comp.BootSound, coords);

        _popup.PopupCoordinates(Loc.GetString("clockwork-cogscarab-activated"), coords, PopupType.Medium);
    }
}
