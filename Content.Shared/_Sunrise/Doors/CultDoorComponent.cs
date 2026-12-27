using Content.Shared.Damage;
using Content.Shared.NPC.Prototypes;
using Content.Shared.Popups;
using Content.Shared.Whitelist;
using Robust.Shared.Audio;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared._Sunrise.Doors;

/// <summary>Списки допуска к культовой двери и параметры реакции на отказ пользователю в доступе.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, AutoGenerateComponentPause]
public sealed partial class CultDoorComponent : Component
{
    [DataField, AutoNetworkedField]
    public EntityWhitelist? Whitelist;

    /// <summary>Дополнительный допуск по NPC-фракциям; достаточно whitelist или любой из этих фракций.</summary>
    [DataField, AutoNetworkedField]
    public List<ProtoId<NpcFactionPrototype>> AllowedFactions = new();

    [DataField, AutoNetworkedField]
    public bool AllowWithoutUser = true;

    /// <summary>Отключает проверку допуска, пока дверь полностью открыта.</summary>
    [DataField, AutoNetworkedField]
    public bool AllowWhenOpen;

    /// <summary>Использовать штатный ElectrifiedComponent: его питание, изоляцию, звук и кулдаун.</summary>
    [DataField]
    public bool Electrocute;

    [DataField]
    public DamageSpecifier? Damage;

    [DataField]
    public float ParalyzeTime;

    /// <summary>Увеличивает оставшуюся длительность паралича до ParalyzeTime, если она меньше заданной.</summary>
    [DataField]
    public bool RefreshParalyze;

    [DataField]
    public float ThrowSpeed;

    /// <summary>Дальность броска в тайлах; ноль включает отбрасывание импульсом.</summary>
    [DataField]
    public float ThrowRange;

    [DataField]
    public bool SkipAirborneThrow;

    /// <summary>Общий для чужака интервал реакций на столкновения; клики не ограничивает.</summary>
    [DataField]
    public TimeSpan BumpCooldown;

    [DataField]
    public float PushbackRatio = 10f;

    /// <summary>Интервал между реакциями одной двери; ноль отключает задержку.</summary>
    [DataField]
    public TimeSpan Cooldown;

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan NextReactionTime;

    [DataField]
    public LocId? DenyPopup;

    [DataField]
    public PopupType PopupType = PopupType.MediumCaution;

    [DataField]
    public SoundSpecifier? DenySound;

    [DataField]
    public bool PrivateDenySound;
}
