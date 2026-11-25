using Content.Server.Roles;
using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared.Interaction;
using Content.Shared.Jittering;
using Content.Shared.Mind;
using Content.Shared.Popups;
using Content.Shared.Roles;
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
    [Dependency] private SharedTransformSystem _transform = default!;

    [Dependency] private EntityQuery<ClockworkCultistComponent> _cultistQuery = default!;
    [Dependency] private EntityQuery<ClockworkSoulVesselComponent> _vesselQuery = default!;
    [Dependency] private EntityQuery<CogscarabComponent> _scarabQuery = default!;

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
        {
            // Наказание не-культиста при попытке вставить вместилище души
            if (_vesselQuery.HasComp(used) && !_cultistQuery.HasComp(user))
            {
                _jittering.DoJitter(user, TimeSpan.FromSeconds(10), true);
                _stuttering.DoStutter(user, TimeSpan.FromSeconds(10), true);
            }
            return false;
        }

        DoInsertVessel(shell, user, used);
        return true;
    }

    public bool CanInsertVessel(Entity<MarauderShellComponent> shell, EntityUid user, EntityUid used, bool quiet = false)
    {
        if (!_vesselQuery.HasComp(used))
            return false;

        if (!_cultistQuery.HasComp(user) || _scarabQuery.HasComp(user))
        {
            if (!quiet)
                _popup.PopupEntity(Loc.GetString("clockwork-marauder-shell-dread"), shell.Owner, user, PopupType.LargeCaution);
            return false;
        }

        if (!_mind.TryGetMind(used, out _, out _))
        {
            if (!quiet)
                _popup.PopupEntity(Loc.GetString("clockwork-marauder-shell-no-soul"), shell.Owner, user, PopupType.MediumCaution);
            return false;
        }

        return true;
    }

    private void DoInsertVessel(Entity<MarauderShellComponent> shell, EntityUid user, EntityUid used)
    {
        var coords = _transform.GetMoverCoordinates(shell.Owner);

        _mind.TryGetMind(used, out var mindId, out _);

        QueueDel(used);
        QueueDel(shell.Owner);

        var marauder = Spawn(shell.Comp.MarauderPrototype, coords);

        if (mindId != default)
        {
            _mind.TransferTo(mindId, marauder, ghostCheckOverride: true);
            if (!_roles.MindHasRole<ClockworkCultistRoleComponent>(mindId))
                _roles.MindAddRole(mindId, MindRoleCultistPrototypeId);
        }

        EnsureComp<ClockworkCultistComponent>(marauder);

        if (shell.Comp.FormSound != null)
            _audio.PlayPvs(shell.Comp.FormSound, coords);

        _popup.PopupCoordinates(Loc.GetString("clockwork-marauder-spawned"), coords, PopupType.Large);
    }
}
