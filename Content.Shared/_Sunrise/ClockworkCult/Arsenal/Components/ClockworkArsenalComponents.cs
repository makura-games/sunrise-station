using Robust.Shared.Audio;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Damage;
using Content.Shared.Weapons.Melee.Events;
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
    /// <summary>Вероятность встраивания в гуманоидного противника при броске, как у копья SS13.</summary>
    [DataField, AutoNetworkedField]
    public float EmbedChance = 0.6f;
}

/// <summary>
/// Задаёт оружию Арсенала особые правила встраивания и физического отскока.
/// Перехват союзниками настраивается отдельно через AllyThrownCatch.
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

    /// <summary>Урон каждого удара в стойке.</summary>
    [DataField, AutoNetworkedField]
    public DamageSpecifier Damage = new();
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
    /// Временный урон каждого удара во время усиления мечника.
    /// </summary>
    [DataField, AutoNetworkedField]
    public DamageSpecifier BuffedDamage = new();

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
    public TimeSpan ConfusionDuration = TimeSpan.FromSeconds(10);

    /// <summary>
    /// Прототип дополнительной дезориентации после вспышки.
    /// </summary>
    [DataField, AutoNetworkedField]
    public EntProtoId ConfusionStatusEffect = "StatusEffectConfusion";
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
    /// <summary>Дополнительные модификаторы защиты поверх текущей брони кирасы.</summary>
    [DataField, AutoNetworkedField]
    public ProtoId<DamageModifierSetPrototype> Modifiers = "SunriseClockworkCuirassHarden";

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
    public TimeSpan ParalyzeDuration = TimeSpan.FromSeconds(1);

    /// <summary>Длительность заикания.</summary>
    [DataField, AutoNetworkedField]
    public TimeSpan StutterDuration = TimeSpan.FromSeconds(2);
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
    public float FireStacks = 0.5f;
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
    /// <summary>На сервере повторная доставка того же удара не должна усиливать огонь.</summary>
    public MeleeHitEvent? LastHit;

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
    public float FireStacks = 0.5f;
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
[RegisterComponent, NetworkedComponent]
public sealed partial class ClockworkJudicialVisorComponent : Component;
