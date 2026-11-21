using Content.Shared.NPC.Prototypes;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared._Sunrise.FactionEquipment.Components;

/// <summary>
/// Faction member component for universal friendly fire prevention and access checks.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, AutoGenerateComponentPause]
public sealed partial class FactionMemberComponent : Component
{
    /// <summary>
    /// Faction IDs this entity belongs to.
    /// </summary>
    [DataField, AutoNetworkedField]
    public HashSet<ProtoId<NpcFactionPrototype>> Factions = new();

    /// <summary>
    /// Whether to prevent attacks and damage against allies sharing at least one faction.
    /// </summary>
    [DataField, AutoNetworkedField]
    public bool PreventFriendlyFire = true;

    /// <summary>
    /// Localization key shown when attempting to attack an ally.
    /// </summary>
    [DataField]
    public LocId FriendlyFirePopup = "sunrise-faction-friendly-fire";

    [DataField]
    public TimeSpan PopupCooldown = TimeSpan.FromSeconds(3.0);

    public EntityUid? LastAttackedEntity;

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan? NextPopupTime;
}
