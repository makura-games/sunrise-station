using Robust.Shared.GameStates;
using Robust.Shared.Localization;
using Robust.Shared.Prototypes;

namespace Content.Shared._Sunrise.ClockworkCult.Components;

/// <summary>
/// Маркер заводного голема.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class ClockworkGolemComponent : Component
{
    /// <summary>Название роли для оставшегося без владельца голема.</summary>
    [DataField]
    public LocId GhostRoleName = "clockwork-golem-ghost-role-name";

    /// <summary>Описание роли для оставшегося без владельца голема.</summary>
    [DataField]
    public LocId GhostRoleDescription = "clockwork-golem-ghost-role-description";

    /// <summary>Правила роли для оставшегося без владельца голема.</summary>
    [DataField]
    public LocId GhostRoleRules = "ghost-role-information-antagonist-rules";

    /// <summary>Командная роль призрака; роль культиста добавляется из его компонента.</summary>
    [DataField]
    public EntProtoId GhostMindRole = "MindRoleGhostRoleTeamAntagonist";
}
