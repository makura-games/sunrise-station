using Content.Server.Ghost.Roles;
using Content.Server.Ghost.Roles.Components;
using Content.Shared._Sunrise.ClockworkCult;
using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared.Mind;
using Robust.Server.Player;
using Robust.Shared.Player;

namespace Content.Server._Sunrise.ClockworkCult.Mobs;

/// <summary>
/// Управляет назначением владельца нового тела заводного голема.
/// </summary>
public sealed partial class ClockworkGolemSystem : EntitySystem
{
    [Dependency] private IPlayerManager _players = default!;
    [Dependency] private SharedMindSystem _mind = default!;
    [Dependency] private GhostRoleSystem _ghostRole = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<ClockworkGolemCreatedEvent>(OnGolemCreated);
    }

    private void OnGolemCreated(ClockworkGolemCreatedEvent args)
    {
        if (TerminatingOrDeleted(args.Golem) || EntityManager.IsQueuedForDeletion(args.Golem) ||
            !TryComp<MindComponent>(args.Mind, out var mind) ||
            _mind.TryGetMind(args.Golem, out _, out _) || HasComp<ActorComponent>(args.Golem))
            return;

        if (mind.UserId is { } userId && _players.TryGetSessionById(userId, out _))
        {
            _mind.TransferTo(args.Mind, args.Golem, ghostCheckOverride: true);
            args.Success = mind.OwnedEntity == args.Golem &&
                           _mind.TryGetMind(args.Golem, out var assigned, out _) && assigned == args.Mind;
            return;
        }

        EnsureComp<GhostTakeoverAvailableComponent>(args.Golem);
        var role = EnsureComp<GhostRoleComponent>(args.Golem);
        role.RoleName = "clockwork-golem-ghost-role-name";
        role.RoleDescription = "clockwork-golem-ghost-role-description";
        role.RoleRules = "ghost-role-information-antagonist-rules";
        role.MindRoles = ["MindRoleGhostRoleTeamAntagonist", Comp<ClockworkCultistComponent>(args.Golem).MindRoleCultistPrototypeId];
        _ghostRole.RegisterGhostRole((args.Golem, role));
        foreach (var registered in _ghostRole.GhostRoles)
        {
            if (registered.Owner == args.Golem)
            {
                args.Success = !role.Taken && HasComp<GhostTakeoverAvailableComponent>(args.Golem) &&
                               !_mind.TryGetMind(args.Golem, out _, out _) && !HasComp<ActorComponent>(args.Golem);
                break;
            }
        }
    }
}
