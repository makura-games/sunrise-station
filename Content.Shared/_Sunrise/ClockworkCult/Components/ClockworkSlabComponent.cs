using Robust.Shared.Utility;
using Content.Shared._Sunrise.ItemEnchant;
using Content.Shared.Item;
using Robust.Shared.Audio;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared._Sunrise.ClockworkCult.Components;

/// <summary>
/// Маркер заводной плиты, вызывающей и подготавливающей чары Ратвара.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class ClockworkSlabComponent : Component
{
    /// <summary>Длительность указателя ритуальной зоны.</summary>
    [DataField]
    public TimeSpan GuidanceDuration = TimeSpan.FromSeconds(30);

    /// <summary>Ресурс значка ритуальной зоны.</summary>
    [DataField]
    public SpriteSpecifier GuidanceIcon = new SpriteSpecifier.Rsi(new ResPath("/Textures/Markers/Waypointers/waypointer.rsi"), "marker1");

    /// <summary>
    /// Идентификатор чар оглушения.
    /// </summary>
    [DataField]
    public ProtoId<ItemEnchantPrototype> StunEnchant = "ClockworkEnchantSlabStun";

    /// <summary>
    /// Идентификатор чар отпирания.
    /// </summary>
    [DataField]
    public ProtoId<ItemEnchantPrototype> KnockEnchant = "ClockworkEnchantSlabKnock";

    /// <summary>
    /// Идентификатор чар преобразования стен.
    /// </summary>
    [DataField]
    public ProtoId<ItemEnchantPrototype> ReformEnchant = "ClockworkEnchantSlabReform";

    /// <summary>
    /// Идентификатор чар телепортации.
    /// </summary>
    [DataField]
    public ProtoId<ItemEnchantPrototype> TeleportEnchant = "ClockworkEnchantSlabTeleport";

    /// <summary>
    /// Идентификатор чар исцеления ран.
    /// </summary>
    [DataField]
    public ProtoId<ItemEnchantPrototype> HealEnchant = "ClockworkEnchantSlabHeal";

    /// <summary>
    /// Идентификатор чар маскировки конструкций и самой плиты.
    /// </summary>
    [DataField]
    public ProtoId<ItemEnchantPrototype> HideEnchant = "ClockworkEnchantSlabHide";

    /// <summary>
    /// Идентификатор чар личного наведения к ритуальной зоне.
    /// </summary>
    [DataField]
    public ProtoId<ItemEnchantPrototype> RitualGuidanceEnchant = "SunriseClockworkEnchantSlabRitualGuidance";

    /// <summary>
    /// Прототип немоты для неправедников при оглушении.
    /// </summary>
    [DataField]
    public EntProtoId MutedStatusEffect = "StatusEffectMuted";

    /// <summary>
    /// Прототип заикания оглушённых целей.
    /// </summary>
    [DataField]
    public EntProtoId StutterStatusEffect = "StatusEffectStutter";

    /// <summary>
    /// Прототип временного принудительного ратварского языка для оглушённых целей.
    /// </summary>
    [DataField]
    public EntProtoId RatvarianStatusEffect = "StatusEffectRatvarianLanguage";

    /// <summary>
    /// Визуальный эффект в точке назначения телепортации.
    /// </summary>
    [DataField]
    public EntProtoId SparkEffectPrototype = "EffectSparks";

    /// <summary>
    /// Прототип замаскированной ложной стены для чар преобразования.
    /// </summary>
    [DataField]
    public EntProtoId FalseWallPrototype = "SunriseWallSolidFalse";

    /// <summary>
    /// Дополнительные прототипы стен для преобразования помимо стен с WallReplacementMarker.
    /// </summary>
    [DataField]
    public HashSet<EntProtoId> ReformableWallPrototypes = new();

    /// <summary>
    /// Звук завершения телепортации плитой.
    /// </summary>
    [DataField]
    public SoundSpecifier TeleportSound = new SoundPathSpecifier("/Audio/Machines/phasein.ogg");

    /// <summary>
    /// Звук снятия болтов двери, отпирания хранилищ или наручников.
    /// </summary>
    [DataField]
    public SoundSpecifier KnockSound = new SoundPathSpecifier("/Audio/Magic/knock.ogg");

    /// <summary>
    /// Звук эффектов плиты: оглушения, лечения, преобразования или маскировки.
    /// </summary>
    [DataField]
    public SoundSpecifier ReformSound = new SoundPathSpecifier("/Audio/_Sunrise/ClockworkCult/cult_spell.ogg");

    /// <summary>
    /// Длительность подготовки короткой телепортации или телепортации к алтарю.
    /// </summary>
    [DataField]
    public TimeSpan TeleportDoAfterDelay = TimeSpan.FromSeconds(1.5);

    /// <summary>
    /// Минимальная дистанция короткой телепортации.
    /// </summary>
    [DataField]
    public float BlinkMinRange = 1.0f;

    /// <summary>
    /// Максимальная дистанция короткой телепортации.
    /// </summary>
    [DataField]
    public float BlinkMaxRange = 7.0f;

    /// <summary>
    /// Длительность сбивания с ног чарами оглушения.
    /// </summary>
    [DataField]
    public TimeSpan StunKnockdownDuration = TimeSpan.FromSeconds(3);

    /// <summary>
    /// Урон выносливости от чар оглушения.
    /// </summary>
    [DataField]
    public float StunStaminaDamage = 55f;

    /// <summary>
    /// Длительность ослепления чарами оглушения.
    /// </summary>
    [DataField]
    public TimeSpan StunFlashDuration = TimeSpan.FromSeconds(2);

    /// <summary>
    /// Длительность немоты от чар оглушения.
    /// </summary>
    [DataField]
    public TimeSpan StunMuteDuration = TimeSpan.FromSeconds(10);

    /// <summary>
    /// Длительность заикания от чар оглушения.
    /// </summary>
    [DataField]
    public TimeSpan StunStutterDuration = TimeSpan.FromSeconds(16);

    /// <summary>
    /// Длительность ратварской речи от чар оглушения.
    /// </summary>
    [DataField]
    public TimeSpan StunRatvarianDuration = TimeSpan.FromSeconds(20);

    /// <summary>
    /// Длительность визуальной дрожи от чар оглушения.
    /// </summary>
    [DataField]
    public TimeSpan StunJitterDuration = TimeSpan.FromSeconds(16);

    /// <summary>
    /// Радиус ЭМИ при оглушении шасси киборга.
    /// </summary>
    [DataField]
    public float StunBorgEmpRange = 2f;

    /// <summary>
    /// Расход энергии ЭМИ при оглушении шасси киборга.
    /// </summary>
    [DataField]
    public float StunBorgEmpEnergy = 10000f;

    /// <summary>
    /// Длительность отключения ЭМИ при оглушении шасси киборга.
    /// </summary>
    [DataField]
    public TimeSpan StunBorgEmpDuration = TimeSpan.FromSeconds(15);

    /// <summary>
    /// Лечение механического урона гуманоидных культистов чарами исцеления.
    /// </summary>
    [DataField]
    public float HumanoidBruteHeal = 30f;

    /// <summary>
    /// Лечение ожогового урона гуманоидных культистов чарами исцеления.
    /// </summary>
    [DataField]
    public float HumanoidBurnHeal = 30f;

    /// <summary>
    /// Общее лечение негуманоидных заводных конструктов чарами исцеления.
    /// </summary>
    [DataField]
    public float ConstructHeal = 50f;

    /// <summary>
    /// Исходный размер предмета до маскировки под игрушку.
    /// </summary>
    [ViewVariables]
    public ProtoId<ItemSizePrototype>? OriginalItemSize;

    /// <summary>
    /// Типы компонентов, скопированных с прототипа игрушки и удаляемых при раскрытии.
    /// </summary>
    [ViewVariables]
    public List<Type> DisguiseAddedComponents = new();

    /// <summary>
    /// Исходные настройки звука компонентов плиты, существовавших до маскировки.
    /// </summary>
    [ViewVariables]
    public Dictionary<Type, (SoundSpecifier? Sound, bool Positional)> DisguiseSavedEmitSounds = new();
}
