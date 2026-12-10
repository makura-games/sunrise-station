using Content.Server._Sunrise.Silicons.Borgs.Components;
using Content.Server.Ghost.Roles.Components;
using Content.Shared.Mind.Components;
using Content.Shared.Silicons.Borgs.Components;
using Robust.Shared.Prototypes;

// ReSharper disable once CheckNamespace
namespace Content.Server.Silicons.Borgs;

/// <summary>
/// Гостевая роль пустого мозга, установленного в ММИ: создание и очистка.
/// Регистрация и снятие регистрации роли происходят через штатный жизненный цикл
/// GhostRoleComponent в GhostRoleSystem (ComponentStartup / ComponentShutdown),
/// поэтому вручную роль здесь не регистрируем и не снимаем с учёта.
/// </summary>
public sealed partial class BorgSystem
{
    /// <inheritdoc/>
    protected override void OnMmiRoleReset(Entity<MMIComponent> ent)
    {
        // Гостевая роль не должна висеть на самом ММИ.
        RemoveGhostRole(ent);
    }

    /// <inheritdoc/>
    protected override void OnMmiBrainInserted(Entity<MMIComponent> ent, EntityUid brain, bool brainHadMind)
    {
        // Занятый до переноса мозг гостевой ролью не становится.
        if (brainHadMind)
            return;

        if (TryComp<MindContainerComponent>(brain, out var mindContainer) && mindContainer.HasMind)
            return;

        // Уже существующую (чужую) гостевую роль не трогаем и свою поверх не создаём.
        if (HasComp<GhostRoleComponent>(brain))
            return;

        var ghostRole = EnsureComp<GhostRoleComponent>(brain);
        EnsureComp<GhostTakeoverAvailableComponent>(brain);

        ghostRole.RoleName = Loc.GetString("mmi-reset-role-name");
        ghostRole.RoleDescription = Loc.GetString("mmi-reset-role-description");
        ghostRole.RoleRules = Loc.GetString("mmi-reset-role-rules");
        ghostRole.JobProto = BorgJobId;
        ghostRole.MindRoles = new List<EntProtoId> { "MindRoleGhostRoleSilicon" };

        // Помечаем роль как созданную ММИ, чтобы при извлечении мозга не снять чужую роль.
        EnsureComp<MmiGhostRoleComponent>(brain);
    }

    /// <inheritdoc/>
    protected override void OnMmiBrainGhostRoleTaken(Entity<MMIComponent> ent, EntityUid brain)
    {
        // Роль занята и разум сейчас перенесётся на ММИ: снимаем только роль системы ММИ,
        // иначе GhostRoleSystem перерегистрирует её при MindRemovedMessage с мозга.
        ClearMmiGhostRole(brain);
    }

    /// <inheritdoc/>
    protected override void OnMmiBrainRemoved(Entity<MMIComponent> ent, EntityUid brain)
    {
        ClearMmiGhostRole(brain);
    }

    private void ClearMmiGhostRole(EntityUid brain)
    {
        if (!HasComp<MmiGhostRoleComponent>(brain))
            return;

        RemComp<MmiGhostRoleComponent>(brain);
        RemoveGhostRole(brain);
    }

    private void RemoveGhostRole(EntityUid uid)
    {
        if (HasComp<GhostRoleComponent>(uid))
            RemComp<GhostRoleComponent>(uid);

        if (HasComp<GhostTakeoverAvailableComponent>(uid))
            RemComp<GhostTakeoverAvailableComponent>(uid);
    }
}
