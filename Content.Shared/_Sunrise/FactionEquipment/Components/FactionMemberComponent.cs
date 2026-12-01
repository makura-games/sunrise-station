using Content.Shared.NPC.Prototypes;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared._Sunrise.FactionEquipment.Components;

/// <summary>
/// Членство во фракциях для защиты от дружественного огня и проверок доступа.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, AutoGenerateComponentPause]
public sealed partial class FactionMemberComponent : Component
{
    /// <summary>
    /// Идентификаторы фракций сущности.
    /// </summary>
    [DataField, AutoNetworkedField]
    public HashSet<ProtoId<NpcFactionPrototype>> Factions = new();

    /// <summary>
    /// Запрещать ли атаки ближнего боя (<c>AttackAttemptEvent</c>) по союзникам с хотя бы одной общей фракцией.
    /// Не распространяется на стрельбу, взрывы, броски и периодический урон.
    /// </summary>
    [DataField, AutoNetworkedField]
    public bool PreventFriendlyFire = true;

    /// <summary>
    /// Ключ локализации при попытке атаковать союзника.
    /// </summary>
    [DataField]
    public LocId FriendlyFirePopup = "sunrise-faction-friendly-fire";

    [DataField]
    public TimeSpan PopupCooldown = TimeSpan.FromSeconds(3.0);

    public EntityUid? LastAttackedEntity;

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan? NextPopupTime;
}
