using Content.Server.Chat.Managers;
using Content.Server.Ghost.Roles;
using Content.Server.Ghost.Roles.Components;
using Content.Shared._Sunrise.ClockworkCult.Components;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Server._Sunrise.ClockworkCult.Heart;

public sealed partial class HeartOfRatvarSystem
{
    [Dependency] private GhostRoleSystem _ghostRoles = default!;
    [Dependency] private IChatManager _recruitmentChat = default!;

    private static readonly EntProtoId Marauder = "SunriseMobClockworkMarauder";

    private void OpenMarauderRole(EntityUid ratvar)
    {
        var role = EnsureComp<GhostRoleComponent>(ratvar);
        role.RoleName = "clockwork-ratvar-marauder-name";
        role.RoleDescription = "clockwork-ratvar-marauder-description";
        role.RoleRules = "ghost-role-information-antagonist-rules";
        role.MindRoles = ["MindRoleGhostRoleTeamAntagonist", "MindRoleClockworkCultist"];

        var ghosts = EntityQueryEnumerator<Content.Shared.Ghost.Components.GhostComponent, ActorComponent>();
        while (ghosts.MoveNext(out _, out _, out var actor))
        {
            _recruitmentChat.DispatchServerMessage(actor.PlayerSession, Loc.GetString("clockwork-ratvar-marauder-available"));
        }
    }

    private void CloseMarauderRole(EntityUid ratvar)
    {
        if (!TerminatingOrDeleted(ratvar))
            RemComp<GhostRoleComponent>(ratvar);
    }

    private void OnTakeMarauderRole(Entity<RatvarJusticiarComponent> ent, ref TakeGhostRoleEvent args)
    {
        if (!args.TookRole)
            args.TookRole = TryRecruitMarauder(ent.AsNullable(), args.Player);
    }

    public bool CanRecruitMarauder(Entity<RatvarJusticiarComponent?> ent, ICommonSession player, bool quiet = false)
    {
        var rule = _ruleSystem.GetRitualRule(ratvar: ent.Owner);
        return rule is { ApocalypseActive: true, VictorySecured: false } &&
            TryGetActiveRatvar(rule, out _) && Resolve(ent, ref ent.Comp, false) && ent.Comp.Enabled &&
            HasComp<GhostRoleComponent>(ent) && !MetaData(ent).EntityPaused &&
            player.AttachedEntity is { } ghost && _ghostQuery.HasComp(ghost);
    }

    public bool TryRecruitMarauder(Entity<RatvarJusticiarComponent?> ent, ICommonSession player)
    {
        if (!CanRecruitMarauder(ent, player) || !TryComp<GhostRoleComponent>(ent, out var role))
            return false;

        _ghostRoles.UnregisterGhostRole((ent.Owner, role));
        var mob = Spawn(Marauder, Transform(ent.Owner).Coordinates);
        _ghostRoles.GhostRoleInternalCreateMindAndTransfer(player, ent.Owner, mob, role);
        CloseMarauderRole(ent.Owner);
        return true;
    }
}
