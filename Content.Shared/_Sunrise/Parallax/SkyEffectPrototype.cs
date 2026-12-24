using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom.Prototype.Array;

namespace Content.Shared._Sunrise.Parallax;

/// <summary>
/// Описывает реакцию неба карты на событие раунда: дополнительные слои параллакса,
/// тонировку космоса, пульсацию и время плавного появления и угасания.
/// </summary>
[Prototype]
public sealed partial class SkyEffectPrototype : IPrototype
{
    /// <inheritdoc/>
    [IdDataField]
    public string ID { get; private set; } = default!;

    /// <summary>
    /// Клиентский прототип параллакса, слои которого рисуются, пока эффект активен.
    /// Строка, потому что прототипы параллакса существуют только на клиенте.
    /// </summary>
    [DataField]
    public string? Parallax;

    /// <summary>
    /// Порядок отрисовки относительно слоёв параллакса. По умолчанию эффект виден поверх всего неба.
    /// При одинаковой глубине эффекты рисуются после слоёв карты в порядке запуска.
    /// </summary>
    [DataField]
    public int DrawDepth = int.MaxValue;

    /// <summary>
    /// Длительность в секундах, если при запуске таймер пропущен или равен нулю.
    /// Явно заданная положительная длительность имеет приоритет.
    /// Для кометы и кораблей это время одного пролёта. Повторный запуск эффекта с этим полем
    /// заменяет предыдущий запуск на той же карте.
    /// Если поле и таймер не заданы, эффект действует до явной остановки.
    /// </summary>
    [DataField]
    public TimeSpan? FallbackDuration;

    /// <summary>
    /// Цвет тонировки космоса. Альфа-канал не используется, силу задаёт <see cref="TintStrength"/>.
    /// </summary>
    [DataField]
    public Color Tint = Color.White;

    /// <summary>
    /// Непрозрачность тонировки при полном весе эффекта, от 0 до 1.
    /// </summary>
    [DataField]
    public float TintStrength;

    /// <summary>
    /// Период пульсации эффекта. Нулевое значение отключает пульсацию.
    /// </summary>
    [DataField]
    public TimeSpan PulsePeriod = TimeSpan.Zero;

    /// <summary>
    /// Глубина пульсации: доля веса, которая циклически убирается, от 0 до 1.
    /// </summary>
    [DataField]
    public float PulseAmount;

    /// <summary>
    /// Длительность плавного появления эффекта.
    /// </summary>
    [DataField]
    public TimeSpan FadeIn = TimeSpan.FromSeconds(5);

    /// <summary>
    /// Длительность плавного угасания после завершения эффекта.
    /// </summary>
    [DataField]
    public TimeSpan FadeOut = TimeSpan.FromSeconds(10);

    /// <summary>
    /// Минимальное время, которое эффект остаётся активным, даже если источник завершился раньше.
    /// Нужно для мгновенных событий вроде ионного шторма.
    /// </summary>
    [DataField]
    public TimeSpan MinDuration = TimeSpan.Zero;

    /// <summary>
    /// Сила гиперпространственного растяжения звёзд неба в полосы, от 0 до 1.
    /// Каждая звезда постепенно вытягивается вдоль направления полёта.
    /// </summary>
    [DataField]
    public float Warp;

    /// <summary>
    /// Цвет, в который перекрашиваются звёзды неба, пока эффект активен.
    /// </summary>
    [DataField]
    public Color StarTint = Color.White;

    /// <summary>
    /// Сила перекраски звёзд при полном весе эффекта, от 0 до 1.
    /// </summary>
    [DataField]
    public float StarTintStrength;

    /// <summary>
    /// Игровые правила, при запуске которых эффект включается на картах станций.
    /// Допускаются abstract-родители: правило подходит, если любой его предок есть в списке.
    /// </summary>
    [DataField(customTypeSerializer: typeof(AbstractPrototypeIdArraySerializer<EntityPrototype>))]
    public string[] GameRules = [];
}
