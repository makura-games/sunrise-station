using Content.Shared.Damage;
using Content.Shared.NPC.Prototypes;
using Content.Shared.Whitelist;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared._Sunrise.FactionEquipment.Components;

/// <summary>
/// Restricts equipment usage to a whitelist and penalizes unauthorized users.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class RestrictedFactionEquipmentComponent : Component
{
    /// <summary>
    /// Whitelist of entities allowed to use this equipment.
    /// </summary>
    [DataField(required: true)]
    public EntityWhitelist AllowedUsers = new();

    /// <summary>
    /// Hostile users (e.g. opposing cults) that receive increased penalties.
    /// </summary>
    [DataField]
    public EntityWhitelist? HostileUsers;

    /// <summary>
    /// Hostile faction IDs that receive severe punishment upon violating access restrictions.
    /// </summary>
    [DataField]
    public List<ProtoId<NpcFactionPrototype>> HostileFactions = new();

    /// <summary>
    /// Damage applied to unauthorized users on interaction attempt.
    /// </summary>
    [DataField]
    public DamageSpecifier? PenaltyDamage;

    /// <summary>
    /// Custom damage specifier applied to hostile users.
    /// </summary>
    [DataField]
    public DamageSpecifier? HostileDamage;

    /// <summary>
    /// Damage multiplier for hostile users if HostileDamage is not set.
    /// </summary>
    [DataField]
    public float HostileDamageMultiplier = 2.0f;

    /// <summary>
    /// Fire stacks applied to ignite hostile users.
    /// </summary>
    [DataField]
    public float HostileFireStacks;

    /// <summary>
    /// Whether hostile users should be ignited.
    /// </summary>
    [DataField]
    public bool IgniteHostile;

    /// <summary>
    /// Knockdown duration applied on violation.
    /// </summary>
    [DataField]
    public TimeSpan KnockdownDuration = TimeSpan.Zero;

    /// <summary>
    /// Stutter duration applied on violation.
    /// </summary>
    [DataField]
    public TimeSpan StutterDuration = TimeSpan.Zero;

    /// <summary>
    /// Whether to force drop the item from hands on violation.
    /// </summary>
    [DataField]
    public bool DropOnFail = true;

    /// <summary>
    /// Whether to damage the attacker when attempting to attack or shoot with this item.
    /// </summary>
    [DataField]
    public bool SelfHitOnAttack = false;

    /// <summary>
    /// Message shown when access is denied.
    /// </summary>
    [DataField]
    public LocId PenaltyPopup = "sunrise-faction-equipment-rejected";

    /// <summary>
    /// Сообщение о наказании при попытке атаковать своим оружием.
    /// </summary>
    [DataField]
    public LocId? SelfHitPopup;

    /// <summary>
    /// Specific message shown to hostile users when access is rejected.
    /// </summary>
    [DataField]
    public LocId? HostilePopupMessage;

    /// <summary>
    /// Whether non-members vomit when failing interaction.
    /// </summary>
    [DataField]
    public bool VomitNonMember;

    /// <summary>
    /// Whether non-members are flashed when failing interaction.
    /// </summary>
    [DataField]
    public bool FlashNonMember;

    /// <summary>
    /// Cooldown between applying penalty damage and stun to the same unauthorized user.
    /// </summary>
    [DataField]
    public TimeSpan PenaltyCooldown = TimeSpan.FromSeconds(2.5);

    /// <summary>
    /// Server-side timestamp cache preventing spam penalties against the same user.
    /// </summary>
    [ViewVariables]
    public Dictionary<EntityUid, TimeSpan> UserPenaltyCooldowns = new();
}
