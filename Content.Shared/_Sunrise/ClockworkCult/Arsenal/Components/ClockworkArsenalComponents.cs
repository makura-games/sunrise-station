using Content.Shared.Damage;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared._Sunrise.ClockworkCult.Arsenal.Components;

/// <summary>
/// Маркер копья Ратвара.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class ClockworkSpearComponent : Component
{
}

/// <summary>
/// Помечает оружие Арсенала Ратвара, которое культисты безопасно перехватывают.
/// Временное подавление втыкания хранится только в серверном состоянии системы.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class ClockworkThrownWeaponComponent : Component
{
}

/// <summary>
/// Маркер мечей Ратвара с выбором чар через UseInHand.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class ClockworkSwordComponent : Component
{
}

/// <summary>
/// Хранит состояние короткой вспышки зачарованного латунного баклера.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, AutoGenerateComponentPause]
public sealed partial class ClockworkBucklerComponent : Component
{
    /// <summary>
    /// Время выключения источника света вспышки баклера.
    /// </summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoNetworkedField, AutoPausedField]
    public TimeSpan LightOffTime;

    /// <summary>
    /// Включён ли временный источник света вспышки.
    /// </summary>
    [DataField, AutoNetworkedField]
    public bool LightFlashActive;
}

/// <summary>
/// Скрывает светящиеся руки раскрытого культиста при ношении в outerClothing.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class ClockworkHideGlowingArmsComponent : Component
{
}

/// <summary>
/// Наносит тупой урон и сбивает с ног при столкновении отброшенной цели с твёрдым неподвижным препятствием.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, AutoGenerateComponentPause]
public sealed partial class ClockworkKnockbackImpactComponent : Component
{
    /// <summary>
    /// Атакующий, вызвавший отбрасывание.
    /// </summary>
    [DataField, AutoNetworkedField]
    public EntityUid? Origin;

    /// <summary>
    /// Тупой урон при столкновении с неподвижной твёрдой стеной или конструкцией.
    /// </summary>
    [DataField, AutoNetworkedField]
    public float BluntDamage = 10f;

    /// <summary>
    /// Длительность сбивания с ног при столкновении со стеной.
    /// </summary>
    [DataField, AutoNetworkedField]
    public TimeSpan KnockdownDuration = TimeSpan.FromSeconds(2);

    /// <summary>
    /// Срок удаления временного трекера даже без события приземления.
    /// </summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoNetworkedField, AutoPausedField]
    public TimeSpan ExpireTime;
}

/// <summary>
/// Чары копья, вызывающие замешательство у поражённых целей.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class ClockworkSpearConfuseEnchantComponent : Component
{
    /// <summary>
    /// Прототип эффекта дезориентации цели.
    /// </summary>
    [DataField, AutoNetworkedField]
    public EntProtoId RainbowStatusEffect = "StatusEffectSeeingRainbow";
}

/// <summary>
/// Чары копья с контактным ЭМИ и уроном выносливости.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class ClockworkSpearDisableEnchantComponent : Component
{
}

/// <summary>
/// Чары молота с сильным дробящим уроном и точечным ЭМИ.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class ClockworkHammerCrushEnchantComponent : Component
{
}

/// <summary>
/// Чары молота, сильно отбрасывающие цели.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class ClockworkHammerKnockoffEnchantComponent : Component
{
}

/// <summary>
/// Чары меча, вызывающие рваные раны и кровопотерю при ударе.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class ClockworkSwordBloodshedEnchantComponent : Component
{
}

/// <summary>
/// Чары меча с временным ускорением атак.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class ClockworkSwordSwordsmanEnchantComponent : Component
{
}

/// <summary>
/// Активное ускорение атак меча.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, AutoGenerateComponentPause]
public sealed partial class ClockworkSwordsmanBuffComponent : Component
{
    /// <summary>
    /// Запрет снятия добавлен этой активацией, а не другим источником.
    /// </summary>
    [DataField, AutoNetworkedField]
    public bool AddedUnremoveable;

    /// <summary>
    /// Время завершения ускорения мечника.
    /// </summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoNetworkedField, AutoPausedField]
    public TimeSpan EndTime;

    /// <summary>
    /// Исходная частота атак для восстановления после усиления.
    /// </summary>
    [DataField, AutoNetworkedField]
    public float OriginalAttackRate = 1.25f;

    /// <summary>
    /// Временный режущий урон каждого удара во время усиления мечника.
    /// </summary>
    [DataField, AutoNetworkedField]
    public float BuffedDamage = 15f;

    /// <summary>
    /// Культист, держащий усиленный меч.
    /// </summary>
    [DataField, AutoNetworkedField]
    public EntityUid? Holder;
}

/// <summary>
/// Чары баклера с ослепляющей вспышкой.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class ClockworkBucklerFlashEnchantComponent : Component
{
    /// <summary>
    /// Прототип дополнительной дезориентации после вспышки.
    /// </summary>
    [DataField, AutoNetworkedField]
    public EntProtoId RainbowStatusEffect = "StatusEffectSeeingRainbow";
}

/// <summary>
/// Чары баклера, сбивающие с ног и отталкивающие атакующих.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class ClockworkBucklerPushoffEnchantComponent : Component
{
    /// <summary>
    /// Прототип эффекта при отталкивании цели.
    /// </summary>
    [DataField, AutoNetworkedField]
    public EntProtoId RainbowStatusEffect = "StatusEffectSeeingRainbow";
}

/// <summary>
/// Чары мантии с кратковременной маскировкой при активации.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class ClockworkRobeInvisEnchantComponent : Component
{
}

/// <summary>
/// Чары мантии с кратковременным ускорением при активации.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class ClockworkRobeSpeedEnchantComponent : Component
{
}

/// <summary>
/// Активная маскировка владельца мантии.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, AutoGenerateComponentPause]
public sealed partial class ClockworkRobeInvisBuffComponent : Component
{
    /// <summary>
    /// Время окончания маскировки мантии.
    /// </summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoNetworkedField, AutoPausedField]
    public TimeSpan EndTime;

    /// <summary>
    /// Владелец, замаскированный мантией.
    /// </summary>
    [DataField, AutoNetworkedField]
    public EntityUid? Wearer;

    /// <summary>
    /// Был ли <c>StealthComponent</c> добавлен этой активацией мантии и подлежит ли удалению при завершении.
    /// </summary>
    [DataField, AutoNetworkedField]
    public bool AddedStealth;
}

/// <summary>
/// Активное ускорение владельца мантии.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, AutoGenerateComponentPause]
public sealed partial class ClockworkRobeSpeedBuffComponent : Component
{
    /// <summary>
    /// Время окончания ускорения.
    /// </summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoNetworkedField, AutoPausedField]
    public TimeSpan EndTime;

    /// <summary>
    /// Владелец, получающий ускорение передвижения.
    /// </summary>
    [DataField, AutoNetworkedField]
    public EntityUid? Wearer;

    /// <summary>
    /// Множитель скорости передвижения во время действия.
    /// </summary>
    [DataField, AutoNetworkedField]
    public float SpeedModifier = 1.35f;
}

/// <summary>
/// Чары брони, отражающие энергетические лучи.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class ClockworkArmorReflectEnchantComponent : Component
{
}

/// <summary>
/// Чары брони, поглощающие одну внешнюю атаку.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class ClockworkArmorAbsorbEnchantComponent : Component
{
}

/// <summary>
/// Чары брони с временным усилением защиты.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class ClockworkArmorHardenEnchantComponent : Component
{
}

/// <summary>
/// Активное усиление модификаторов защиты брони.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, AutoGenerateComponentPause]
public sealed partial class ClockworkCuirassHardenBuffComponent : Component
{
    /// <summary>
    /// Время окончания усиления пластин.
    /// </summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoNetworkedField, AutoPausedField]
    public TimeSpan EndTime;

    /// <summary>
    /// Владелец, активировавший усиленные пластины.
    /// </summary>
    [DataField, AutoNetworkedField]
    public EntityUid? Wearer;

    /// <summary>
    /// Сохранённые исходные модификаторы брони для восстановления после усиления.
    /// </summary>
    public DamageModifierSet? OriginalModifiers;
}

/// <summary>
/// Чары перчаток, ускоряющие безоружные атаки.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class ClockworkGlovesFastpunchEnchantComponent : Component
{
}

/// <summary>
/// Чары перчаток, оглушающие при безоружных атаках.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class ClockworkGlovesStunhandEnchantComponent : Component
{
}

/// <summary>
/// Чары перчаток, поджигающие цели при безоружной атаке.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class ClockworkGlovesFireEnchantComponent : Component
{
}

/// <summary>
/// Активное ускорение безоружных атак.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, AutoGenerateComponentPause]
public sealed partial class ClockworkGlovesFastpunchBuffComponent : Component
{
    /// <summary>
    /// Время окончания ускорения ударов.
    /// </summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoNetworkedField, AutoPausedField]
    public TimeSpan EndTime;

    /// <summary>
    /// Владелец с увеличенной частотой безоружных атак.
    /// </summary>
    [DataField, AutoNetworkedField]
    public EntityUid? Wearer;

    /// <summary>
    /// Множитель частоты безоружных атак во время действия.
    /// </summary>
    [DataField, AutoNetworkedField]
    public float AttackRateMultiplier = 3f;
}

/// <summary>
/// Активное усиление поджигающих безоружных атак.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, AutoGenerateComponentPause]
public sealed partial class ClockworkGlovesFireBuffComponent : Component
{
    /// <summary>
    /// Время окончания эффекта красного пламени.
    /// </summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoNetworkedField, AutoPausedField]
    public TimeSpan EndTime;

    /// <summary>
    /// Владелец, чьи безоружные атаки поджигают неправедников.
    /// </summary>
    [DataField, AutoNetworkedField]
    public EntityUid? Wearer;

    /// <summary>
    /// Число стаков огня за безоружную атаку.
    /// </summary>
    [DataField, AutoNetworkedField]
    public float FireStacks = 1.5f;
}

/// <summary>
/// Выдаёт действие для активации выбранных чар предмета.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class ClockworkEnchantActivatableComponent : Component
{
    /// <summary>
    /// Прототип действия для активации выбранных чар.
    /// </summary>
    [DataField, AutoNetworkedField]
    public EntProtoId Action = "ActionClockworkActivateEnchant";

    /// <summary>
    /// Созданная сущность действия предмета.
    /// </summary>
    [DataField, AutoNetworkedField]
    public EntityUid? ActionEntity;
}

/// <summary>
/// Позволяет культистам переключать судебный визор между защитой от вспышек и ночным зрением.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class ClockworkJudicialVisorComponent : Component
{
    /// <summary>
    /// Активно ли ночное зрение визора.
    /// </summary>
    [DataField, AutoNetworkedField]
    public bool IsActive;

    /// <summary>
    /// Прототип действия переключения режима судебного визора.
    /// </summary>
    [DataField, AutoNetworkedField]
    public EntProtoId ToggleAction = "ActionToggleJudicialVisor";

    /// <summary>
    /// Созданная сущность действия переключения.
    /// </summary>
    [DataField, AutoNetworkedField]
    public EntityUid? ToggleActionEntity;
}
