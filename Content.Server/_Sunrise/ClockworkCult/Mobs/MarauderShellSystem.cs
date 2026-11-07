using Content.Server.Roles;
using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared._Sunrise.CollectiveMind;
using Content.Shared._Sunrise.FactionEquipment.Components;
using Content.Shared.Interaction;
using Content.Shared.Jittering;
using Content.Shared.Mind;
using Content.Shared.NPC.Prototypes;
using Content.Shared.NPC.Systems;
using Content.Shared.Popups;
using Content.Shared.Roles;
using Content.Shared.Speech.Components;
using Content.Shared.Speech.EntitySystems;
using Robust.Server.Audio;
using Robust.Shared.Prototypes;

namespace Content.Server._Sunrise.ClockworkCult.Mobs;

public sealed partial class MarauderShellSystem : EntitySystem
{
    [Dependency] private SharedMindSystem _mind = default!;
    [Dependency] private SharedRoleSystem _roles = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private AudioSystem _audio = default!;
    [Dependency] private SharedJitteringSystem _jittering = default!;
    [Dependency] private StutteringSystem _stuttering = default!;
    [Dependency] private NpcFactionSystem _faction = default!;

    [Dependency] private EntityQuery<ClockworkCultistComponent> _cultistQuery = default!;
    [Dependency] private EntityQuery<ClockworkSoulVesselComponent> _vesselQuery = default!;
    [Dependency] private EntityQuery<TransformComponent> _xformQuery = default!;

    private static readonly ProtoId<NpcFactionPrototype> ClockworkFactionId = "ClockworkCult";
    private static readonly EntProtoId MindRoleCultistPrototypeId = "MindRoleClockworkCultist";

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<MarauderShellComponent, InteractUsingEvent>(OnInteractUsing);
    }

    private void OnInteractUsing(Entity<MarauderShellComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled)
            return;

        if (TryInsertVessel(ent, args.User, args.Used))
            args.Handled = true;
    }

    public bool TryInsertVessel(Entity<MarauderShellComponent> shell, EntityUid user, EntityUid used)
    {
        if (!CanInsertVessel(shell, user, used))
            return false;

        DoInsertVessel(shell, user, used);
        return true;
    }

    public bool CanInsertVessel(Entity<MarauderShellComponent> shell, EntityUid user, EntityUid used, bool quiet = false)
    {
        if (!_vesselQuery.HasComp(used))
            return false;

        if (!_cultistQuery.HasComp(user))
        {
            if (!quiet)
            {
                _jittering.DoJitter(user, TimeSpan.FromSeconds(10), true);
                _stuttering.DoStutter(user, TimeSpan.FromSeconds(10), true);
                _popup.PopupClient(Loc.GetString("clockwork-marauder-shell-dread"), shell.Owner, user, PopupType.LargeCaution);
            }
            return false;
        }

        if (!_mind.TryGetMind(used, out _, out _))
        {
            if (!quiet)
                _popup.PopupClient(Loc.GetString("clockwork-marauder-shell-no-soul"), shell.Owner, user, PopupType.MediumCaution);
            return false;
        }

        return true;
    }

    private void DoInsertVessel(Entity<MarauderShellComponent> shell, EntityUid user, EntityUid used)
    {
        var coords = _xformQuery.GetComponent(shell.Owner).Coordinates;

        _mind.TryGetMind(used, out var mindId, out _);

        QueueDel(used);
        QueueDel(shell.Owner);

        var marauder = Spawn(shell.Comp.MarauderPrototype, coords);

        if (mindId != default)
        {
            _mind.TransferTo(mindId, marauder);
            _roles.MindAddRole(mindId, MindRoleCultistPrototypeId);
        }

        EnsureComp<ClockworkCultistComponent>(marauder);

        var faction = EnsureComp<FactionMemberComponent>(marauder);
        if (!faction.Factions.Contains(ClockworkFactionId))
            faction.Factions.Add(ClockworkFactionId);

        _faction.AddFaction(marauder, ClockworkFactionId);

        var collective = EnsureComp<CollectiveMindComponent>(marauder);
        if (!collective.Minds.Contains("ClockworkCult"))
            collective.Minds.Add("ClockworkCult");

        EnsureComp<RatvarianLanguageComponent>(marauder);

        if (shell.Comp.FormSound != null)
            _audio.PlayPvs(shell.Comp.FormSound, coords);

        _popup.PopupCoordinates(Loc.GetString("clockwork-marauder-spawned"), coords, PopupType.Large);
    }
}
