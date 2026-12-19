using Content.Shared.Damage;
using Content.Shared.NPC.Prototypes;
using Content.Shared.Whitelist;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared._Sunrise.FactionEquipment.Components;

/// <summary>
/// Ограничивает использование экипировки списком допуска и наказывает чужаков.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class RestrictedFactionEquipmentComponent : Component
{
    /// <summary>Эмоция при наказании.</summary>
    [DataField]
    public string PenaltyEmote = "Scream";

    /// <summary>Количество огня при включённом поджигании без отдельного значения.</summary>
    [DataField]
    public float DefaultHostileFireStacks = 3f;

    /// <summary>Длительность ослепления.</summary>
    [DataField]
    public TimeSpan FlashDuration = TimeSpan.FromSeconds(4);

    /// <summary>Сила ослепления.</summary>
    [DataField]
    public float FlashStrength = 0.8f;

    /// <summary>
    /// Список допуска к использованию экипировки.
    /// </summary>
    [DataField(required: true)]
    public EntityWhitelist AllowedUsers = new();

    /// <summary>Проверять допуск пользователя при перетаскивании.</summary>
    [DataField]
    public bool RestrictPulling;

    /// <summary>Проверять допуск пользователя при захвате гравитационным оружием.</summary>
    [DataField]
    public bool RestrictTethering;

    /// <summary>Ограничивать помещение в контейнеры, включая руки.</summary>
    [DataField]
    public bool RestrictContainers;

    /// <summary>Допустимые владельцы контейнеров; при включённом ограничении пустой список запрещает все контейнеры.</summary>
    [DataField]
    public EntityWhitelist? AllowedContainers;

    /// <summary>Сообщение при отказе поместить предмет в закрываемый ящик или шкаф.</summary>
    [DataField]
    public LocId? ContainerRejectionPopup;

    /// <summary>Общий для предмета интервал штрафного урона при попытках перетаскивания.</summary>
    [DataField]
    public TimeSpan PullPenaltyCooldown = TimeSpan.FromSeconds(1.5);

    /// <summary>Серверное время следующего штрафа за перетаскивание.</summary>
    [ViewVariables]
    public TimeSpan NextPullPenaltyTime;

    /// <summary>
    /// Враждебные пользователи, например другой культ, с усиленными штрафами.
    /// </summary>
    [DataField]
    public EntityWhitelist? HostileUsers;

    /// <summary>
    /// Враждебные фракции с усиленным наказанием при нарушении доступа.
    /// </summary>
    [DataField]
    public List<ProtoId<NpcFactionPrototype>> HostileFactions = new();

    /// <summary>
    /// Урон чужакам при попытке взаимодействия.
    /// </summary>
    [DataField]
    public DamageSpecifier? PenaltyDamage;

    /// <summary>
    /// Особый урон враждебным пользователям.
    /// </summary>
    [DataField]
    public DamageSpecifier? HostileDamage;

    /// <summary>
    /// Множитель урона врагам при отсутствии HostileDamage.
    /// </summary>
    [DataField]
    public float HostileDamageMultiplier = 2.0f;

    /// <summary>
    /// Стаки огня для поджигания врагов.
    /// </summary>
    [DataField]
    public float HostileFireStacks;

    /// <summary>
    /// Поджигать ли врагов.
    /// </summary>
    [DataField]
    public bool IgniteHostile;

    /// <summary>
    /// Длительность сбивания с ног при нарушении.
    /// </summary>
    [DataField]
    public TimeSpan KnockdownDuration = TimeSpan.Zero;

    /// <summary>
    /// Длительность заикания при нарушении.
    /// </summary>
    [DataField]
    public TimeSpan StutterDuration = TimeSpan.Zero;

    /// <summary>
    /// Выбрасывать ли предмет из рук при нарушении.
    /// </summary>
    [DataField]
    public bool DropOnFail = true;

    /// <summary>
    /// Наносить ли урон атакующему при попытке атаки или выстрела этим предметом.
    /// </summary>
    [DataField]
    public bool SelfHitOnAttack = false;

    /// <summary>
    /// Сообщение об отказе в доступе.
    /// </summary>
    [DataField]
    public LocId PenaltyPopup = "sunrise-faction-equipment-rejected";

    /// <summary>
    /// Сообщение о наказании при попытке атаковать своим оружием.
    /// </summary>
    [DataField]
    public LocId? SelfHitPopup;

    /// <summary>
    /// Сообщение врагам об отказе в доступе.
    /// </summary>
    [DataField]
    public LocId? HostilePopupMessage;

    /// <summary>
    /// Вызывать ли рвоту у чужаков при отказе во взаимодействии.
    /// </summary>
    [DataField]
    public bool VomitNonMember;

    /// <summary>
    /// Ослеплять ли чужаков при отказе во взаимодействии.
    /// </summary>
    [DataField]
    public bool FlashNonMember;

    /// <summary>
    /// Задержка между штрафным уроном и оглушением одного чужака.
    /// </summary>
    [DataField]
    public TimeSpan PenaltyCooldown = TimeSpan.FromSeconds(2.5);

    /// <summary>
    /// Серверный кеш времени, исключающий частые штрафы одному пользователю.
    /// </summary>
    [ViewVariables]
    public Dictionary<EntityUid, TimeSpan> UserPenaltyCooldowns = new();
}
