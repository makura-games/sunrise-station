using Content.Shared.Chemistry.Reagent;
using Content.Shared.FixedPoint;
using Content.Shared._Sunrise.ItemEnchant;
using Content.Shared._Sunrise.WorldConversion;
using Content.Shared.Damage;
using Robust.Shared.Audio;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared._Sunrise.ClockworkCult.Components;

/// <summary>
/// Компонент центральной реликвии культа — Сердца Ратвара.
/// Хранит состояние трёх печатей, перегрев чар, таймеры пульса/тиканья и настраиваемые прототипы.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(raiseAfterAutoHandleState: true, fieldDeltas: true), AutoGenerateComponentPause]
public sealed partial class HeartOfRatvarComponent : Component
{
    /// <summary>Энергия ЭМИ базовой реконструкции.</summary>
    [DataField]
    public float HumanoidEmpEnergy = 50000f;

    /// <summary>Длительность ЭМИ реконструкции.</summary>
    [DataField]
    public TimeSpan HumanoidEmpDuration = TimeSpan.FromSeconds(5);

    /// <summary>Длительность паралича реконструкции.</summary>
    [DataField]
    public TimeSpan HumanoidParalyzeDuration = TimeSpan.FromSeconds(5);

    /// <summary>Дальность доступа к Сердцу для зачарования.</summary>
    [DataField, AutoNetworkedField]
    public float EnchantInteractionRange = 2.5f;

    /// <summary>Предпочитаемая дистанция появления деталей.</summary>
    [DataField, AutoNetworkedField]
    public float PartSpawnDistance = 15f;

    /// <summary>Лечение по типам; отрицательные значения уменьшают урон.</summary>
    [DataField]
    public DamageSpecifier EnchantPulseHealDamage = new()
    {
        DamageDict =
        {
            ["Blunt"] = -30,
            ["Slash"] = -25,
            ["Piercing"] = -25,
            ["Heat"] = -40,
            ["Shock"] = -20,
            ["Cold"] = -20,
        }
    };

    /// <summary>Лечение по типам; отрицательные значения уменьшают урон.</summary>
    [DataField]
    public DamageSpecifier BasicPulseHealDamage = new()
    {
        DamageDict =
        {
            ["Blunt"] = -10,
            ["Slash"] = -10,
            ["Piercing"] = -10,
            ["Heat"] = -15,
            ["Shock"] = -15,
        }
    };

    /// <summary>Энергия ЭМИ зачарованного пульса.</summary>
    [DataField]
    public float EmpEnergy = 50000f;

    /// <summary>Длительность ЭМИ пульса.</summary>
    [DataField]
    public TimeSpan EmpDuration = TimeSpan.FromSeconds(15);

    /// <summary>Энергия ЭМИ оглушения боргов.</summary>
    [DataField]
    public float BorgStunEmpEnergy = 50000f;

    /// <summary>Длительность ЭМИ оглушения боргов.</summary>
    [DataField]
    public TimeSpan BorgStunEmpDuration = TimeSpan.FromSeconds(15);

    /// <summary>Длительность паралича.</summary>
    [DataField]
    public TimeSpan ParalyzeDuration = TimeSpan.FromSeconds(8);

    /// <summary>Длительность немоты.</summary>
    [DataField]
    public TimeSpan MuteDuration = TimeSpan.FromSeconds(10);

    /// <summary>Длительность языка Ратвара.</summary>
    [DataField]
    public TimeSpan RatvarianDuration = TimeSpan.FromSeconds(20);

    /// <summary>Количество эпинефрина при лечении.</summary>
    [DataField]
    public FixedPoint2 EpinephrineAmount = FixedPoint2.New(5);

    /// <summary>Реагент лечебного пульса.</summary>
    [DataField]
    public ProtoId<ReagentPrototype> EpinephrineReagent = "Epinephrine";

    /// <summary>
    /// Активна ли печать циферблата (пока активна — Сердце не пульсирует и не зачаровывается).
    /// </summary>
    [DataField, AutoNetworkedField]
    public bool CurseDial = true;

    /// <summary>
    /// Активна ли печать верхнего механизма.
    /// </summary>
    [DataField, AutoNetworkedField]
    public bool CurseUpper = true;

    /// <summary>
    /// Активна ли печать нижнего механизма.
    /// </summary>
    [DataField, AutoNetworkedField]
    public bool CurseLower = true;

    /// <summary>
    /// Количество оставшихся печатей на Сердце.
    /// </summary>
    public int TotalCurses => (CurseDial ? 1 : 0) + (CurseUpper ? 1 : 0) + (CurseLower ? 1 : 0);

    /// <summary>
    /// Перегрето ли Сердце после зачарованного пульса (сбрасывается после следующего обычного пульса).
    /// </summary>
    [DataField, AutoNetworkedField]
    public bool Overheated;

    /// <summary>
    /// Активен ли ритуал призыва Ковчега.
    /// </summary>
    [DataField]
    public bool Summoning;

    /// <summary>
    /// Время следующего пульса Сердца.
    /// </summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan NextPulse = TimeSpan.Zero;

    /// <summary>
    /// Интервал между пульсами Сердца (по DM — 30 секунд).
    /// </summary>
    [DataField]
    public TimeSpan PulseInterval = TimeSpan.FromSeconds(30);

    /// <summary>
    /// Время следующего звука тиканья Сердца.
    /// </summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan NextTick = TimeSpan.Zero;

    /// <summary>
    /// Интервал тиканья активного Сердца (по DM — 4 секунды).
    /// </summary>
    [DataField]
    public TimeSpan TickInterval = TimeSpan.FromSeconds(4);

    /// <summary>
    /// Текущий радиус волны пульса (растёт с каждым пульсом на <see cref="CaptureRangeStep"/> до <see cref="MaxCaptureRange"/>).
    /// </summary>
    [DataField]
    public float CaptureRange = 3f;

    /// <summary>
    /// Прирост радиуса пульса за один удар Сердца.
    /// </summary>
    [DataField]
    public float CaptureRangeStep = 2f;

    /// <summary>
    /// Максимальный радиус волны пульса.
    /// </summary>
    [DataField]
    public float MaxCaptureRange = 15f;

    /// <summary>
    /// Общее количество выполненных пульсов.
    /// </summary>
    [DataField]
    public int PulseCount;

    /// <summary>
    /// Исцеление самого Сердца при каждом пульсе (по DM — до 300 HP).
    /// </summary>
    [DataField]
    public DamageSpecifier SelfHealDamage = new()
    {
        DamageDict =
        {
            ["Blunt"] = -300,
            ["Slash"] = -300,
            ["Piercing"] = -300,
            ["Heat"] = -300,
            ["Shock"] = -300,
            ["Cold"] = -300,
            ["Structural"] = -300,
        }
    };

    /// <summary>
    /// Максимальная дистанция для установки перетаскиваемого циферблата на Сердце.
    /// </summary>
    [DataField]
    public float DialInstallRange = 3.2f;

    /// <summary>
    /// Стоимость запуска Ковчега Странным осколком (в энергии культа, по DM — 250).
    /// </summary>
    [DataField]
    public int SummonArkPowerCost = 250;

    /// <summary>
    /// Карта конверсии мира, применяемая при обычных пульсах.
    /// </summary>
    [DataField]
    public ProtoId<WorldConversionMapPrototype> ConversionMap = "ClockworkWorldConversion";

    /// <summary>
    /// Прототип чары ЭМИ-пульса.
    /// </summary>
    [DataField]
    public ProtoId<ItemEnchantPrototype> EmpEnchantId = "ClockworkEnchantHeartEmp";

    /// <summary>
    /// Прототип чары исцеляющего пульса.
    /// </summary>
    [DataField]
    public ProtoId<ItemEnchantPrototype> HealEnchantId = "ClockworkEnchantHeartHeal";

    /// <summary>
    /// Прототип чары оглушающего пульса.
    /// </summary>
    [DataField]
    public ProtoId<ItemEnchantPrototype> StunEnchantId = "ClockworkEnchantHeartStun";

    /// <summary>
    /// Прототип Ковчега Правосудия, заменяющего Сердце при запуске ритуала.
    /// </summary>
    [DataField]
    public EntProtoId ArkPrototype = "SunriseArkOfClockworkJusticar";

    /// <summary>
    /// Визуальный эффект пульса Сердца.
    /// </summary>
    [DataField]
    public EntProtoId PulseEffectPrototype = "SunriseEffectHeartPulse";

    /// <summary>
    /// Прототип детали циферблата, спавнящейся при призыве Сердца.
    /// </summary>
    [DataField]
    public EntProtoId SealDialPrototype = "SunriseClockworkSealDial";

    /// <summary>
    /// Прототип верхней детали, спавнящейся при призыве Сердца.
    /// </summary>
    [DataField]
    public EntProtoId SealUpperPrototype = "SunriseClockworkSealUpper";

    /// <summary>
    /// Прототип нижней детали, спавнящейся при призыве Сердца.
    /// </summary>
    [DataField]
    public EntProtoId SealLowerPrototype = "SunriseClockworkSealLower";

    /// <summary>
    /// Статус-эффект немоты (StatusEffectNew) от оглушающего пульса.
    /// </summary>
    [DataField]
    public EntProtoId MutedStatusEffect = "StatusEffectMuted";

    /// <summary>
    /// Статус-эффект искажения речи языком Ратвара (StatusEffectNew) от оглушающего пульса.
    /// </summary>
    [DataField]
    public EntProtoId RatvarianLanguageStatusEffect = "StatusEffectRatvarianLanguage";

    /// <summary>
    /// Звук сердцебиения при пульсе.
    /// </summary>
    [DataField]
    public SoundSpecifier HeartBeatSound = new SoundPathSpecifier("/Audio/_Sunrise/ClockworkCult/heart_beat.ogg", AudioParams.Default.WithMaxDistance(7f));

    /// <summary>
    /// Звук тиканья активного Сердца.
    /// </summary>
    [DataField]
    public SoundSpecifier TickSound = new SoundPathSpecifier("/Audio/_Sunrise/ClockworkCult/heart_tick_tock.ogg", AudioParams.Default.WithMaxDistance(7f).WithRolloffFactor(2.5f));

    /// <summary>
    /// Звук разрушения Сердца.
    /// </summary>
    [DataField]
    public SoundSpecifier DestroySound = new SoundPathSpecifier("/Audio/_Sunrise/ClockworkCult/forge_destroy.ogg");

    /// <summary>
    /// Звук успешной установки небесной детали в Сердце.
    /// </summary>
    [DataField]
    public SoundSpecifier PartInstallSound = new SoundPathSpecifier("/Audio/_Sunrise/ClockworkCult/integration_cog_install.ogg");

    /// <summary>
    /// Активный аудиопоток тиканья Сердца (для исключения наложения звуков).
    /// </summary>
    public EntityUid? TickAudioStream;

    /// <summary>
    /// Активный аудиопоток пульса Сердца (для исключения наложения звуков).
    /// </summary>
    public EntityUid? PulseAudioStream;
}
