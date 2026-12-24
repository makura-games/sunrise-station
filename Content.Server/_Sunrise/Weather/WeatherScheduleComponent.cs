using Content.Shared.Destructible.Thresholds;
using Robust.Shared.Audio;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Server._Sunrise.Weather;

/// <summary>
/// Расписание погоды. Вешается на карту и по кругу проводит её через стадии <see cref="WeatherStage"/>.
/// </summary>
[RegisterComponent, AutoGenerateComponentPause, Access(typeof(WeatherScheduleSystem))]
public sealed partial class WeatherScheduleComponent : Component
{
    /// <summary>
    /// Сколько секунд проходит от появления карты до первого предупреждения.
    /// </summary>
    [DataField]
    public MinMax FirstDelay = new(600, 780);

    /// <summary>
    /// Сколько секунд длится затишье между концом одной погоды и предупреждением о следующей.
    /// </summary>
    [DataField]
    public MinMax Interval = new(360, 600);

    /// <summary>
    /// Как погода учащается и удлиняется к концу раунда.
    /// </summary>
    [DataField]
    public WeatherEscalation Escalation = new();

    /// <summary>
    /// Погода, из которой выбирается следующая.
    /// </summary>
    [DataField(required: true)]
    public List<WeatherScheduleEntry> Entries = new();

    /// <summary>
    /// Цвет сообщений о погоде в чате.
    /// </summary>
    [DataField]
    public Color MessageColor = Color.FromHex("#E08A3C");

    /// <summary>
    /// Текущая стадия.
    /// </summary>
    [ViewVariables]
    public WeatherStage Stage;

    /// <summary>
    /// Когда текущая стадия закончится.
    /// </summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan NextStage;

    /// <summary>
    /// Погода текущего круга. В затишье пусто.
    /// </summary>
    [ViewVariables]
    public WeatherScheduleEntry? Current;

    /// <summary>
    /// Длительность предупреждений вместо указанной в записях.
    /// </summary>
    [ViewVariables]
    public TimeSpan? WarningDuration;
}

/// <summary>
/// Стадии одного круга погоды.
/// </summary>
public enum WeatherStage : byte
{
    Calm,
    Warning,
    Active,
    Ending,
}

/// <summary>
/// Усиление погоды к концу раунда. Множители плавно меняются от единицы до указанных значений.
/// </summary>
[DataDefinition]
public sealed partial class WeatherEscalation
{
    /// <summary>
    /// Время раунда, с которого погода начинает усиливаться.
    /// </summary>
    [DataField]
    public TimeSpan Start;

    /// <summary>
    /// Время раунда, к которому множители достигают указанных значений.
    /// </summary>
    [DataField]
    public TimeSpan End;

    /// <summary>
    /// Множитель затишья между погодой.
    /// </summary>
    [DataField]
    public float IntervalMultiplier = 1f;

    /// <summary>
    /// Множитель длительности активной стадии.
    /// </summary>
    [DataField]
    public float DurationMultiplier = 1f;
}

/// <summary>
/// Один вариант погоды в расписании.
/// </summary>
[DataDefinition]
public sealed partial class WeatherScheduleEntry
{
    /// <summary>
    /// Вес при случайном выборе.
    /// </summary>
    [DataField]
    public float Weight = 1f;

    /// <summary>
    /// Предвестник, по которому люди понимают, что пора в укрытие.
    /// </summary>
    [DataField(required: true)]
    public WeatherFixedStage Warning = default!;

    /// <summary>
    /// Сама погода. Она опасна, если на её прототипе есть <see cref="WeatherHazardComponent"/>.
    /// </summary>
    [DataField(required: true)]
    public WeatherRandomStage Active = default!;

    /// <summary>
    /// Затухание. Без него погода стихает в конце активной стадии.
    /// </summary>
    [DataField]
    public WeatherFixedStage? Ending;
}

/// <summary>
/// Погода одной стадии и сообщение, с которым стадия начинается.
/// Погода 15 секунд набирает силу и столько же стихает. Чтобы сила не менялась рывком,
/// последней стадии круга нужно не меньше 30 секунд, остальным больше 15.
/// </summary>
[ImplicitDataDefinitionForInheritors]
public abstract partial class WeatherScheduleStage
{
    /// <summary>
    /// Прототип сущности погоды.
    /// </summary>
    [DataField(required: true)]
    public EntProtoId Weather;

    /// <summary>
    /// Сообщение всем на карте. Получает параметр seconds, длительность стадии в секундах.
    /// </summary>
    [DataField]
    public LocId? Message;

    /// <summary>
    /// Звук, с которым приходит сообщение.
    /// </summary>
    [DataField]
    public SoundSpecifier? Sound;
}

/// <summary>
/// Стадия постоянной длины.
/// </summary>
public sealed partial class WeatherFixedStage : WeatherScheduleStage
{
    /// <summary>
    /// Сколько длится стадия.
    /// </summary>
    [DataField(required: true)]
    public TimeSpan Duration;
}

/// <summary>
/// Стадия случайной длины.
/// </summary>
public sealed partial class WeatherRandomStage : WeatherScheduleStage
{
    /// <summary>
    /// Сколько секунд длится стадия.
    /// </summary>
    [DataField(required: true)]
    public MinMax Duration;
}
