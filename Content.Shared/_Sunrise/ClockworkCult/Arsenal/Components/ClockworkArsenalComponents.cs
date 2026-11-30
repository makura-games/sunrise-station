using Robust.Shared.Audio;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Damage;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared._Sunrise.ClockworkCult.Arsenal.Components;

/// <summary>
/// Маркер копья Ратвара.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class ClockworkSpearComponent : Component
{
    /// <summary>Звук механики предмета.</summary>
    [DataField, AutoNetworkedField]
    public SoundSpecifier SparksSound = new SoundCollectionSpecifier("sparks");

    /// <summary>Урон чужаку при броске.</summary>
    [DataField, AutoNetworkedField]
    public DamageSpecifier NonCultistDamage = new() { DamageDict = { ["Piercing"] = 25 } };

}

/// <summary>
/// Настраивает срабатывание чар ратварского копья при попадании в ближнем бою.
/// </summary>
[RegisterComponent]
public sealed partial class ClockworkSpearMeleeEnchantComponent : Component
{
    [DataField]
    public bool RequiresWielding = true;
}

/// <summary>
/// Помечает оружие Арсенала Ратвара, которое культисты безопасно перехватывают.
/// Временное подавление втыкания хранится только в серверном состоянии системы.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class ClockworkThrownWeaponComponent : Component
{
    /// <summary>Звук механики предмета.</summary>
    [DataField, AutoNetworkedField]
    public SoundSpecifier CatchSound = new SoundPathSpecifier("/Audio/_Sunrise/ClockworkCult/throwtap.ogg");

    /// <summary>Звук механики предмета.</summary>
    [DataField, AutoNetworkedField]
    public SoundSpecifier ClashSound = new SoundPathSpecifier("/Audio/_Sunrise/ClockworkCult/clash.ogg");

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
    /// <summary>Звук механики предмета.</summary>
    [DataField, AutoNetworkedField]
    public SoundSpecifier SmashSound = new SoundPathSpecifier("/Audio/_Sunrise/ClockworkCult/smash.ogg");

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
    /// <summary>Длительность дезориентации.</summary>
    [DataField, AutoNetworkedField]
    public TimeSpan RainbowDuration = TimeSpan.FromSeconds(30);

    /// <summary>Длительность заикания.</summary>
    [DataField, AutoNetworkedField]
    public TimeSpan StutterDuration = TimeSpan.FromSeconds(25);

    /// <summary>Длительность дрожи.</summary>
    [DataField, AutoNetworkedField]
    public TimeSpan JitterDuration = TimeSpan.FromSeconds(12);

    /// <summary>
    /// Прототип эффекта дезориентации цели.
    /// </summary>
    [DataField, AutoNetworkedField]
    public EntProtoId RainbowStatusEffect = "StatusEffectSeeingRainbow";
}

/// <summary>
/// Чары копья с контактным ЭМИ и уроном выносливости.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class ClockworkSpearDisableEnchantComponent : Component
{
    /// <summary>Звук механики предмета.</summary>
    [DataField, AutoNetworkedField]
    public SoundSpecifier SparksSound = new SoundCollectionSpecifier("sparks");

    /// <summary>Радиус ЭМИ для борга.</summary>
    [DataField, AutoNetworkedField]
    public float BorgEmpRange = 1.5f;

    /// <summary>Энергия ЭМИ для борга.</summary>
    [DataField, AutoNetworkedField]
    public float BorgEmpEnergy = 1500f;

    /// <summary>Радиус ЭМИ для гуманоида.</summary>
    [DataField, AutoNetworkedField]
    public float HumanoidEmpRange = 1.2f;

    /// <summary>Энергия ЭМИ для гуманоида.</summary>
    [DataField, AutoNetworkedField]
    public float HumanoidEmpEnergy = 5000f;

    /// <summary>Длительность ЭМИ.</summary>
    [DataField, AutoNetworkedField]
    public TimeSpan EmpDuration = TimeSpan.FromSeconds(10);

    /// <summary>Урон выносливости.</summary>
    [DataField, AutoNetworkedField]
    public float StaminaDamage = 65f;

}

/// <summary>
/// Чары молота с сильным дробящим уроном и точечным ЭМИ.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class ClockworkHammerCrushEnchantComponent : Component
{
    /// <summary>Звук механики предмета.</summary>
    [DataField, AutoNetworkedField]
    public SoundSpecifier SparksSound = new SoundCollectionSpecifier("sparks");

    /// <summary>Длительность сбивания.</summary>
    [DataField, AutoNetworkedField]
    public TimeSpan KnockdownDuration = TimeSpan.FromSeconds(3);

    /// <summary>Дополнительный урон.</summary>
    [DataField, AutoNetworkedField]
    public DamageSpecifier BonusDamage = new() { DamageDict = { ["Blunt"] = 15 } };

    /// <summary>Радиус ЭМИ.</summary>
    [DataField, AutoNetworkedField]
    public float EmpRange = 0.75f;

    /// <summary>Энергия ЭМИ.</summary>
    [DataField, AutoNetworkedField]
    public float EmpEnergy = 50f;

    /// <summary>Длительность ЭМИ.</summary>
    [DataField, AutoNetworkedField]
    public TimeSpan EmpDuration = TimeSpan.FromSeconds(10);

}

/// <summary>
/// Чары молота, сильно отбрасывающие цели.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class ClockworkHammerKnockoffEnchantComponent : Component
{
    /// <summary>Звук механики предмета.</summary>
    [DataField, AutoNetworkedField]
    public SoundSpecifier SparksSound = new SoundCollectionSpecifier("sparks");

    /// <summary>Дальность броска.</summary>
    [DataField, AutoNetworkedField]
    public float ThrowDistance = 6f;

    /// <summary>Скорость броска.</summary>
    [DataField, AutoNetworkedField]
    public float ThrowSpeed = 16f;

    /// <summary>Тупой урон столкновения.</summary>
    [DataField, AutoNetworkedField]
    public float ImpactDamage = 10f;

    /// <summary>Сбивание при столкновении.</summary>
    [DataField, AutoNetworkedField]
    public TimeSpan ImpactKnockdownDuration = TimeSpan.FromSeconds(2);

}

/// <summary>
/// Чары меча, вызывающие рваные раны и кровопотерю при ударе.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class ClockworkSwordBloodshedEnchantComponent : Component
{
    /// <summary>Звук механики предмета.</summary>
    [DataField, AutoNetworkedField]
    public SoundSpecifier PierceSound = new SoundPathSpecifier("/Audio/Weapons/pierce.ogg");

    /// <summary>Прирост кровотечения.</summary>
    [DataField, AutoNetworkedField]
    public float BleedAmount = 12f;

}

/// <summary>
/// Чары меча с временным ускорением атак.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class ClockworkSwordSwordsmanEnchantComponent : Component
{
    /// <summary>Звук механики предмета.</summary>
    [DataField, AutoNetworkedField]
    public SoundSpecifier SparksSound = new SoundCollectionSpecifier("sparks");

    /// <summary>Длительность ускорения.</summary>
    [DataField, AutoNetworkedField]
    public TimeSpan Duration = TimeSpan.FromSeconds(9);

    /// <summary>Множитель скорости атак.</summary>
    [DataField, AutoNetworkedField]
    public float AttackRateMultiplier = 2f;

    /// <summary>Режущий урон в стойке.</summary>
    [DataField, AutoNetworkedField]
    public float Damage = 15f;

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
    /// <summary>Звук механики предмета.</summary>
    [DataField, AutoNetworkedField]
    public SoundSpecifier FlashSound = new SoundPathSpecifier("/Audio/Weapons/flash.ogg");

    /// <summary>Радиус света.</summary>
    [DataField, AutoNetworkedField]
    public float LightRadius = 2f;

    /// <summary>Энергия света.</summary>
    [DataField, AutoNetworkedField]
    public float LightEnergy = 1.5f;

    /// <summary>Длительность света.</summary>
    [DataField, AutoNetworkedField]
    public TimeSpan LightDuration = TimeSpan.FromSeconds(0.2);

    /// <summary>Радиус целей.</summary>
    [DataField, AutoNetworkedField]
    public float TargetRange = 3f;

    /// <summary>Дальность видимости.</summary>
    [DataField, AutoNetworkedField]
    public float VisibilityRange = 3.2f;

    /// <summary>Длительность вспышки.</summary>
    [DataField, AutoNetworkedField]
    public TimeSpan FlashDuration = TimeSpan.FromSeconds(4);

    /// <summary>Сила вспышки.</summary>
    [DataField, AutoNetworkedField]
    public float FlashStrength = 0.8f;

    /// <summary>Длительность дезориентации.</summary>
    [DataField, AutoNetworkedField]
    public TimeSpan RainbowDuration = TimeSpan.FromSeconds(10);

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
    /// <summary>Звук механики предмета.</summary>
    [DataField, AutoNetworkedField]
    public SoundSpecifier SparksSound = new SoundCollectionSpecifier("sparks");

    /// <summary>Длительность сбивания.</summary>
    [DataField, AutoNetworkedField]
    public TimeSpan KnockdownDuration = TimeSpan.FromSeconds(2);

    /// <summary>Длительность дезориентации.</summary>
    [DataField, AutoNetworkedField]
    public TimeSpan RainbowDuration = TimeSpan.FromSeconds(10);

    /// <summary>Дальность броска.</summary>
    [DataField, AutoNetworkedField]
    public float ThrowDistance = 3f;

    /// <summary>Скорость броска.</summary>
    [DataField, AutoNetworkedField]
    public float ThrowSpeed = 8f;

    /// <summary>Тупой урон столкновения.</summary>
    [DataField, AutoNetworkedField]
    public float ImpactDamage = 10f;

    /// <summary>Сбивание при столкновении.</summary>
    [DataField, AutoNetworkedField]
    public TimeSpan ImpactKnockdownDuration = TimeSpan.FromSeconds(2);

    /// <summary>
    /// Прототип эффекта при отталкивании цели.
    /// </summary>
    [DataField, AutoNetworkedField]
    public EntProtoId RainbowStatusEffect = "StatusEffectSeeingRainbow";
}

/// <summary>
/// Чары мантии с кратковременной маскировкой при активации.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class ClockworkRobeInvisEnchantComponent : Component
{
    /// <summary>Звук механики предмета.</summary>
    [DataField, AutoNetworkedField]
    public SoundSpecifier SmokeSound = new SoundPathSpecifier("/Audio/_Sunrise/ClockworkCult/smoke.ogg");

    /// <summary>Длительность действия чар.</summary>
    [DataField, AutoNetworkedField]
    public TimeSpan Duration = TimeSpan.FromSeconds(10);

}

/// <summary>
/// Чары мантии с кратковременным ускорением при активации.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class ClockworkRobeSpeedEnchantComponent : Component
{
    /// <summary>Звук механики предмета.</summary>
    [DataField, AutoNetworkedField]
    public SoundSpecifier SwooshSound = new SoundPathSpecifier("/Audio/_Sunrise/ClockworkCult/thudswoosh.ogg");

    /// <summary>Длительность действия чар.</summary>
    [DataField, AutoNetworkedField]
    public TimeSpan Duration = TimeSpan.FromSeconds(8);

    /// <summary>Множитель скорости.</summary>
    [DataField, AutoNetworkedField]
    public float SpeedModifier = 1.35f;

}

/// <summary>
/// Активная маскировка владельца мантии.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, AutoGenerateComponentPause]
public sealed partial class ClockworkRobeInvisBuffComponent : Component
{
    /// <summary>Исходное включение чужой маскировки.</summary>
    [AutoNetworkedField]
    public bool OriginalStealthEnabled;
    /// <summary>Исходная видимость чужой маскировки.</summary>
    [AutoNetworkedField]
    public float OriginalStealthVisibility;

    /// <summary>Была ли блокировка снятия добавлена именно этим эффектом.</summary>
    [AutoNetworkedField]
    public bool AddedUnremoveable;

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
    /// <summary>Была ли блокировка снятия добавлена именно этим эффектом.</summary>
    [AutoNetworkedField]
    public bool AddedUnremoveable;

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
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class ClockworkArmorReflectEnchantComponent : Component
{
    /// <summary>Звук механики предмета.</summary>
    [DataField, AutoNetworkedField]
    public SoundSpecifier SparksSound = new SoundCollectionSpecifier("sparks");

}

/// <summary>
/// Чары брони, поглощающие одну внешнюю атаку.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class ClockworkArmorAbsorbEnchantComponent : Component
{
    /// <summary>Звук механики предмета.</summary>
    [DataField, AutoNetworkedField]
    public SoundSpecifier SparksSound = new SoundCollectionSpecifier("sparks");

    /// <summary>Типы боевого урона, расходующие поглощение при отсутствии внешнего источника.</summary>
    [DataField, AutoNetworkedField]
    public HashSet<ProtoId<DamageTypePrototype>> CombatDamageTypes = ["Blunt", "Slash", "Piercing", "Heat", "Shock"];

}

/// <summary>
/// Чары брони с временным усилением защиты.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class ClockworkArmorHardenEnchantComponent : Component
{
    /// <summary>Звук механики предмета.</summary>
    [DataField, AutoNetworkedField]
    public SoundSpecifier ClashSound = new SoundPathSpecifier("/Audio/_Sunrise/ClockworkCult/clash.ogg");

    /// <summary>Длительность действия чар.</summary>
    [DataField, AutoNetworkedField]
    public TimeSpan Duration = TimeSpan.FromSeconds(12);

    /// <summary>Радиус света.</summary>
    [DataField, AutoNetworkedField]
    public float LightRadius = 1.5f;

    /// <summary>Энергия света.</summary>
    [DataField, AutoNetworkedField]
    public float LightEnergy = 1.5f;

}

/// <summary>
/// Активное усиление модификаторов защиты брони.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, AutoGenerateComponentPause]
public sealed partial class ClockworkCuirassHardenBuffComponent : Component
{
    /// <summary>Была ли блокировка снятия добавлена именно этим эффектом.</summary>
    [AutoNetworkedField]
    public bool AddedUnremoveable;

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
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class ClockworkGlovesFastpunchEnchantComponent : Component
{
    /// <summary>Звук механики предмета.</summary>
    [DataField, AutoNetworkedField]
    public SoundSpecifier SmashSound = new SoundPathSpecifier("/Audio/_Sunrise/ClockworkCult/smash.ogg");

    /// <summary>Длительность действия чар.</summary>
    [DataField, AutoNetworkedField]
    public TimeSpan Duration = TimeSpan.FromSeconds(6);

    /// <summary>Множитель скорости ударов.</summary>
    [DataField, AutoNetworkedField]
    public float AttackRateMultiplier = 3f;

}

/// <summary>
/// Чары перчаток, оглушающие при безоружных атаках.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class ClockworkGlovesStunhandEnchantComponent : Component
{
    /// <summary>Звук механики предмета.</summary>
    [DataField, AutoNetworkedField]
    public SoundSpecifier EGlovesSound = new SoundPathSpecifier("/Audio/Weapons/egloves.ogg");

    /// <summary>Длительность паралича.</summary>
    [DataField, AutoNetworkedField]
    public TimeSpan ParalyzeDuration = TimeSpan.FromSeconds(5);

    /// <summary>Длительность сбивания.</summary>
    [DataField, AutoNetworkedField]
    public TimeSpan KnockdownDuration = TimeSpan.FromSeconds(5);

    /// <summary>Длительность заикания.</summary>
    [DataField, AutoNetworkedField]
    public TimeSpan StutterDuration = TimeSpan.FromSeconds(5);

}

/// <summary>
/// Чары перчаток, поджигающие цели при безоружной атаке.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class ClockworkGlovesFireEnchantComponent : Component
{
    /// <summary>Звук механики предмета.</summary>
    [DataField, AutoNetworkedField]
    public SoundSpecifier SearSound = new SoundPathSpecifier("/Audio/_Sunrise/ClockworkCult/searwall.ogg");

    /// <summary>Длительность действия чар.</summary>
    [DataField, AutoNetworkedField]
    public TimeSpan Duration = TimeSpan.FromSeconds(5);

    /// <summary>Количество огня.</summary>
    [DataField, AutoNetworkedField]
    public float FireStacks = 1.5f;

}

/// <summary>
/// Активное ускорение безоружных атак.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, AutoGenerateComponentPause]
public sealed partial class ClockworkGlovesFastpunchBuffComponent : Component
{
    /// <summary>Была ли блокировка снятия добавлена именно этим эффектом.</summary>
    [AutoNetworkedField]
    public bool AddedUnremoveable;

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
    /// <summary>Была ли блокировка снятия добавлена именно этим эффектом.</summary>
    [AutoNetworkedField]
    public bool AddedUnremoveable;

    /// <summary>Звук механики предмета.</summary>
    [DataField, AutoNetworkedField]
    public SoundSpecifier SearSound = new SoundPathSpecifier("/Audio/_Sunrise/ClockworkCult/searwall.ogg");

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
    /// <summary>Звук механики предмета.</summary>
    [DataField, AutoNetworkedField]
    public SoundSpecifier VisorOnSound = new SoundPathSpecifier("/Audio/_Sunrise/Items/Goggles/activate.ogg");

    /// <summary>Звук механики предмета.</summary>
    [DataField, AutoNetworkedField]
    public SoundSpecifier VisorOffSound = new SoundPathSpecifier("/Audio/_Sunrise/Items/Goggles/deactivate.ogg");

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
