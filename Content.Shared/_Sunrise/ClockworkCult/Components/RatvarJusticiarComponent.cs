using Content.Shared.Damage;
using System.Numerics;
using Content.Shared._Sunrise.WorldConversion;
using Robust.Shared.Audio;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared._Sunrise.ClockworkCult.Components;

/// <summary>
/// Компонент пробуждённого Ратвара, Заводного Юстициара.
/// Плавно перемещается по станции, обращает окружение в небесную латунь, исцеляет праведников и поддерживает звуковой фон.
/// </summary>
[RegisterComponent, AutoGenerateComponentPause]
public sealed partial class RatvarJusticiarComponent : Component
{
    /// <summary>Роль превращённого существа.</summary>
    [DataField]
    public EntProtoId MindRoleCultistPrototype = "MindRoleClockworkCultist";

    /// <summary>Лечение по типам; отрицательные значения уменьшают урон.</summary>
    [DataField]
    public DamageSpecifier AnimalHealing = new()
    {
        DamageDict =
        {
            ["Blunt"] = -200,
            ["Slash"] = -200,
            ["Piercing"] = -200,
            ["Heat"] = -200,
            ["Shock"] = -200,
            ["Cold"] = -200,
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

    /// <summary>Дальность поиска целей.</summary>
    [DataField]
    public float TargetSearchRange = 45f;

    /// <summary>Нижняя граница множителя интервала поворота.</summary>
    [DataField]
    public float DirectionIntervalMinMultiplier = 0.85f;

    /// <summary>Верхняя граница множителя интервала поворота.</summary>
    [DataField]
    public float DirectionIntervalMaxMultiplier = 1.3f;

    /// <summary>Скорость сглаживания направления.</summary>
    [DataField]
    public float DirectionBlendRate = 0.9f;

    /// <summary>Максимальный случайный поворот в радианах.</summary>
    [DataField]
    public float MaxRandomTurn = 1.13f;

    /// <summary>
    /// Интервал между импульсами преобразования окружения.
    /// </summary>
    [DataField]
    public TimeSpan ConversionInterval = TimeSpan.FromSeconds(1.5);

    /// <summary>
    /// Время следующего импульса преобразования окружения.
    /// </summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan NextConversion = TimeSpan.Zero;

    /// <summary>
    /// Радиус преобразования окружения и исцеления культистов.
    /// </summary>
    [DataField]
    public float ConversionRadius = 8f;

    /// <summary>
    /// Карта конверсии мира, применяемая вокруг Ратвара.
    /// </summary>
    [DataField]
    public ProtoId<WorldConversionMapPrototype> ConversionMap = "ClockworkWorldConversion";

    /// <summary>
    /// Скорость плавного полёта Ратвара по станции (~0.42 тайла/сек — медленное, величавое парение).
    /// </summary>
    [DataField]
    public float MoveSpeed = 0.42f;

    /// <summary>
    /// Базовый интервал перевыбора направления движения Ратвара.
    /// </summary>
    [DataField]
    public TimeSpan DirectionChangeInterval = TimeSpan.FromSeconds(7.0);

    /// <summary>
    /// Время следующего перевыбора направления движения.
    /// </summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan NextDirectionChange = TimeSpan.Zero;

    /// <summary>
    /// Текущий сглаженный единичный вектор движения Ратвара.
    /// </summary>
    [DataField]
    public Vector2 CurrentDirection = Vector2.UnitX;

    /// <summary>
    /// Целевой единичный вектор движения, к которому плавно поворачивается Ратвар.
    /// </summary>
    [DataField]
    public Vector2 DesiredDirection = Vector2.UnitX;

    /// <summary>
    /// Радиус оглушения взглядом (по умолчанию 8 тайлов).
    /// </summary>
    [DataField]
    public float MesmerizeRange = 8f;

    /// <summary>
    /// Интервал проверки взгляда Ратвара на неверных.
    /// </summary>
    [DataField]
    public TimeSpan MesmerizeInterval = TimeSpan.FromSeconds(3.0);

    /// <summary>
    /// Время следующей проверки оглушения взглядом.
    /// </summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan NextMesmerize = TimeSpan.Zero;

    /// <summary>
    /// Длительность оглушения неверного от взгляда Ратвара.
    /// </summary>
    [DataField]
    public TimeSpan MesmerizeStunDuration = TimeSpan.FromSeconds(5.0);

    /// <summary>
    /// Радиус поглощения и перековки мобов/киборгов/ИИ вокруг Ратвара (с учётом его крупного спрайта).
    /// </summary>
    [DataField]
    public float ConsumeRange = 5f;

    /// <summary>
    /// Интервал тика поглощения и перековки в ближней ауре Ратвара.
    /// </summary>
    [DataField]
    public TimeSpan ConsumeInterval = TimeSpan.FromSeconds(1.0);

    /// <summary>
    /// Время следующего тика поглощения в ближней ауре.
    /// </summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan NextConsume = TimeSpan.Zero;

    /// <summary>
    /// Прототип заводного мародёра для перековки в ауре Ратвара.
    /// </summary>
    [DataField]
    public EntProtoId MarauderPrototype = "SunriseMobClockworkMarauder";

    /// <summary>
    /// Прототип когскараба для перековки в ауре Ратвара.
    /// </summary>
    [DataField]
    public EntProtoId CogscarabPrototype = "SunriseMobCogscarab";

    /// <summary>
    /// Прототип киборга для перековки в ауре Ратвара (далее немедленно конвертируется в заводного киборга).
    /// </summary>
    [DataField]
    public EntProtoId CyborgPrototype = "PlayerBorgBattery";

    /// <summary>
    /// Визуальный эффект перековки в ближней ауре Ратвара.
    /// </summary>
    [DataField]
    public EntProtoId ReforgeEffectPrototype = "SunriseClockworkGearConvertEffect";

    /// <summary>
    /// Звук перековки тела в заводное создание Ратвара.
    /// </summary>
    [DataField]
    public SoundSpecifier ReforgeSound = new SoundPathSpecifier("/Audio/_Sunrise/ClockworkCult/constructform.ogg");
}
