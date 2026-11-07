using Content.Server.Ghost.Roles;
using Content.Server.Ghost.Roles.Components;
using Content.Server.Roles;
using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared._Sunrise.CollectiveMind;
using Content.Shared._Sunrise.FactionEquipment.Components;
using Content.Shared.Interaction.Events;
using Content.Shared.Mind;
using Content.Shared.Mind.Components;
using Content.Shared.NPC.Prototypes;
using Content.Shared.NPC.Systems;
using Content.Shared.Popups;
using Content.Shared.Roles;
using Content.Shared.Speech.Components;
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
    [Dependency] private NpcFactionSystem _faction = default!;

    [Dependency] private EntityQuery<ClockworkCultistComponent> _cultistQuery = default!;
    [Dependency] private EntityQuery<CogscarabFabricatorComponent> _fabricatorQuery = default!;
    [Dependency] private EntityQuery<TransformComponent> _xformQuery = default!;

    private static readonly ProtoId<NpcFactionPrototype> ClockworkFactionId = "ClockworkCult";
    private static readonly EntProtoId MindRoleCultistPrototypeId = "MindRoleClockworkCultist";

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<CogscarabShellComponent, UseInHandEvent>(OnUseInHand);
        SubscribeLocalEvent<CogscarabShellComponent, MindAddedMessage>(OnMindAdded);
    }

    private void OnUseInHand(Entity<CogscarabShellComponent> ent, ref UseInHandEvent args)
    {
        if (args.Handled)
            return;

        if (TryActivateShell(ent, args.User))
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
                _popup.PopupClient(Loc.GetString("clockwork-cogscarab-shell-not-cultist"), shell.Owner, user, PopupType.SmallCaution);
            return false;
        }

        if (HasComp<GhostTakeoverAvailableComponent>(shell.Owner))
        {
            if (!quiet)
                _popup.PopupClient(Loc.GetString("clockwork-cogscarab-shell-already-searching"), shell.Owner, user, PopupType.Medium);
            return false;
        }

        return true;
    }

    private void DoActivateShell(Entity<CogscarabShellComponent> shell, EntityUid user)
    {
        _toggleableGhostRole.ActivateGhostRole(shell.Owner);
        _popup.PopupEntity(Loc.GetString("clockwork-cogscarab-shell-booting"), shell.Owner, user);
    }

    private void OnMindAdded(Entity<CogscarabShellComponent> ent, ref MindAddedMessage args)
    {
        var coords = _xformQuery.GetComponent(ent.Owner).Coordinates;
        _mind.TryGetMind(ent.Owner, out var mindId, out _);

        var fabUid = ent.Comp.Fabricator;

        QueueDel(ent.Owner);

        var scarab = Spawn(ent.Comp.ScarabMobPrototype, coords);

        if (mindId != default)
        {
            _mind.TransferTo(mindId, scarab);
            _roles.MindAddRole(mindId, MindRoleCultistPrototypeId);
        }

        EnsureComp<ClockworkCultistComponent>(scarab);

        var faction = EnsureComp<FactionMemberComponent>(scarab);
        if (!faction.Factions.Contains(ClockworkFactionId))
            faction.Factions.Add(ClockworkFactionId);

        _faction.AddFaction(scarab, ClockworkFactionId);

        var collective = EnsureComp<CollectiveMindComponent>(scarab);
        if (!collective.Minds.Contains("ClockworkCult"))
            collective.Minds.Add("ClockworkCult");

        EnsureComp<RatvarianLanguageComponent>(scarab);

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
