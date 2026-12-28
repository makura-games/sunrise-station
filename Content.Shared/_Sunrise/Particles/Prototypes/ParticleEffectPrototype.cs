using System.Numerics;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom.Prototype.Array;
using Robust.Shared.Utility;

namespace Content.Shared._Sunrise.Particles.Prototypes;

/// <summary>
/// Ключ числовой кривой: множителя размера, скорости, прозрачности или темпа эмиссии.
/// </summary>
[DataDefinition]
public sealed partial class ParticleFloatCurveKey : IParticleCurveKey<float>
{
    /// <summary>Момент жизни от 0 до 1.</summary>
    [DataField(required: true)]
    public float Time { get; private set; }

    /// <summary>Значение кривой в этот момент.</summary>
    [DataField(required: true)]
    public float Value { get; private set; }
}

/// <summary>
/// Ключ градиента цвета.
/// </summary>
[DataDefinition]
public sealed partial class ParticleColorCurveKey : IParticleCurveKey<Color>
{
    /// <summary>Момент жизни от 0 до 1.</summary>
    [DataField(required: true)]
    public float Time { get; private set; }

    /// <summary>Альфа-канал учитывается и умножается на кривую прозрачности, если она задана.</summary>
    [DataField(required: true)]
    public Color Color { get; private set; }

    Color IParticleCurveKey<Color>.Value => Color;
}

/// <summary>
/// Ключ векторной кривой силы или смещения. Экранные координаты: X — вправо, Y — вверх.
/// </summary>
[DataDefinition]
public sealed partial class ParticleVector2CurveKey : IParticleCurveKey<Vector2>
{
    /// <summary>Момент жизни от 0 до 1.</summary>
    [DataField(required: true)]
    public float Time { get; private set; }

    /// <summary>Значение кривой в этот момент.</summary>
    [DataField(required: true)]
    public Vector2 Value { get; private set; }
}

/// <summary>
/// Выпускает <see cref="Count"/> частиц через <see cref="Time"/> после запуска эмиттера.
/// </summary>
[DataDefinition]
public sealed partial class ParticleBurstData
{
    /// <summary>Задержка от запуска эмиттера. Всплеск после окончания <c>Duration</c> не сработает.</summary>
    [DataField]
    public TimeSpan Time { get; private set; }

    /// <summary>Число частиц при высоком качестве и интенсивности 1, не больше <c>MaxCount</c>.</summary>
    [DataField]
    public int Count { get; private set; } = 10;
}

/// <summary>
/// Область, в которой появляются частицы.
/// </summary>
public enum ParticleEmissionShapeType : byte
{
    /// <summary>Все частицы появляются в точке эмиттера.</summary>
    Point,

    /// <summary>Случайная точка на окружности.</summary>
    CircleEdge,

    /// <summary>Случайная точка внутри круга.</summary>
    CircleFill,

    /// <summary>Случайная точка внутри прямоугольника.</summary>
    Box,

    /// <summary>Точка на отрезке, ориентированном по <see cref="ParticleEffectPrototype.EmitAngle"/>.</summary>
    Line,

    /// <summary>Равномерно от вершины к расширяющемуся основанию.</summary>
    Triangle,
}

/// <summary>
/// Откуда эмиттер берёт направление, если оно не задано целью или углом во время работы.
/// </summary>
public enum ParticleEmissionDirectionMode : byte
{
    /// <summary>Фиксированный угол из прототипа.</summary>
    Prototype,

    /// <summary>По измеренной мировой скорости эмиттера.</summary>
    EmitterVelocity,

    /// <summary>Против измеренной мировой скорости эмиттера.</summary>
    OppositeEmitterVelocity,

    /// <summary>От центра эмиттера через точку появления частицы.</summary>
    RadialOutward,

    /// <summary>От точки появления частицы к центру эмиттера.</summary>
    RadialInward,
}

/// <summary>
/// Насколько настойчиво эффект претендует на общий бюджет частиц.
/// </summary>
public enum ParticleEffectPriority : byte
{
    /// <summary>Чистое украшение: до 70% общего бюджета, первым вытесняется при нехватке.</summary>
    Decorative,

    /// <summary>Фоновые эффекты объектов: до 85% общего бюджета.</summary>
    Ambient,

    /// <summary>Отклик на действие игрока: до 95% общего бюджета.</summary>
    Interaction,

    /// <summary>
    /// Важно для геймплея: игнорирует настройку качества и работает даже при выключенных частицах,
    /// но ниже высокого качества ограничен 64 частицами на эмиттер.
    /// </summary>
    Critical,
}

/// <summary>
/// Форма области эмиссии. Используются только поля выбранного <see cref="Type"/>.
/// </summary>
[DataDefinition]
public sealed partial class ParticleEmissionShapeData
{
    /// <summary>Вид формы.</summary>
    [DataField]
    public ParticleEmissionShapeType Type { get; private set; } = ParticleEmissionShapeType.Point;

    /// <summary>Радиус для круглых форм.</summary>
    [DataField]
    public float Radius { get; private set; } = 0.5f;

    /// <summary>Половины сторон прямоугольника.</summary>
    [DataField]
    public Vector2 BoxExtents { get; private set; } = new(0.5f, 0.5f);

    /// <summary>Начало отрезка в локальных координатах эмиссии: положительный Y идёт вдоль <c>EmitAngle</c>.</summary>
    [DataField]
    public Vector2 LineStart { get; private set; }

    /// <summary>Конец отрезка в локальных координатах эмиссии: положительный Y идёт вдоль <c>EmitAngle</c>.</summary>
    [DataField]
    public Vector2 LineEnd { get; private set; } = Vector2.UnitY;

    /// <summary>Расстояние от вершины до основания треугольника.</summary>
    [DataField]
    public float TriangleLength { get; private set; } = 0.5f;

    /// <summary>Половина ширины основания треугольника.</summary>
    [DataField]
    public float TriangleHalfWidth { get; private set; } = 0.2f;
}

/// <summary>
/// Переиспользуемое описание эффекта частиц: один эмиттер с одной текстурой.
/// </summary>
[Prototype]
public sealed partial class ParticleEffectPrototype : IPrototype, IInheritingPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    [ParentDataField(typeof(AbstractPrototypeIdArraySerializer<ParticleEffectPrototype>))]
    public string[]? Parents { get; private set; }

    [NeverPushInheritance]
    [AbstractDataField]
    public bool Abstract { get; private set; }

    #region Внешний вид

    /// <summary>Текстура частицы: состояние RSI или путь к отдельной текстуре.</summary>
    [DataField(required: true)]
    public SpriteSpecifier Sprite { get; private set; } = default!;

    /// <summary>Цвет в начале жизни. Не используется, если задан <see cref="ColorOverLifetime"/>.</summary>
    [DataField]
    public Color StartColor { get; private set; } = Color.White;

    /// <summary>Цвет в конце жизни. Не используется, если задан <see cref="ColorOverLifetime"/>.</summary>
    [DataField]
    public Color EndColor { get; private set; } = Color.Transparent;

    /// <summary>Градиент цвета по времени жизни. Заменяет переход от <see cref="StartColor"/> к <see cref="EndColor"/>.</summary>
    [DataField]
    public List<ParticleColorCurveKey> ColorOverLifetime { get; private set; } = new();

    /// <summary>Кривая прозрачности по времени жизни, умножается на альфа-канал цвета.</summary>
    [DataField]
    public List<ParticleFloatCurveKey> AlphaOverLifetime { get; private set; } = new();

    /// <summary>ID прототипа шейдера. Строка, потому что прототип шейдера существует только на клиенте.</summary>
    [DataField]
    public string? Shader { get; private set; }

    /// <summary>Порядок отрисовки: большее значение рисуется поверх.</summary>
    [DataField]
    public int RenderLayer { get; private set; }

    /// <summary>Приоритет при нехватке бюджета: высокий приоритет вытесняет декоративные частицы.</summary>
    [DataField]
    public ParticleEffectPriority Priority { get; private set; } = ParticleEffectPriority.Ambient;

    /// <summary>
    /// Минимальное качество, при котором эффект выпускает частицы.
    /// Постоянный эмиттер ниже этого уровня спит и просыпается при повышении качества.
    /// </summary>
    [DataField]
    public ParticleQualityLevel MinimumQuality { get; private set; } = ParticleQualityLevel.Low;

    #endregion

    #region Размер

    /// <summary>
    /// Размер всего кадра текстуры в мировых единицах, включая прозрачные поля:
    /// разреженным спрайтам нужно значение больше видимого размера.
    /// </summary>
    [DataField]
    public float ParticleSize { get; private set; } = 0.2f;

    /// <summary>Независимый масштаб ширины и высоты частицы до применения кривой размера.</summary>
    [DataField]
    public Vector2 ParticleScale { get; private set; } = Vector2.One;

    /// <summary>Случайный разброс размера частицы.</summary>
    [DataField]
    public float SizeVariance { get; private set; }

    /// <summary>Множитель размера по времени жизни.</summary>
    [DataField]
    public List<ParticleFloatCurveKey> SizeOverLifetime { get; private set; } = new();

    /// <summary>Вытягивает частицу вдоль скорости: 0 — без вытягивания, больше — след как от размытия в движении.</summary>
    [DataField]
    public float StretchFactor { get; private set; }

    #endregion

    #region Время жизни

    /// <summary>Время жизни частицы. Короче 0,05 секунды не бывает.</summary>
    [DataField]
    public TimeSpan Lifetime { get; private set; } = TimeSpan.FromSeconds(1);

    /// <summary>Случайный разброс времени жизни частицы.</summary>
    [DataField]
    public TimeSpan LifetimeVariance { get; private set; } = TimeSpan.FromSeconds(0.2);

    #endregion

    #region Движение

    /// <summary>Начальная скорость в мировых единицах в секунду.</summary>
    [DataField]
    public float Speed { get; private set; } = 1f;

    /// <summary>Случайный разброс начальной скорости.</summary>
    [DataField]
    public float SpeedVariance { get; private set; } = 0.3f;

    /// <summary>Множитель скорости по времени жизни.</summary>
    [DataField]
    public List<ParticleFloatCurveKey> SpeedOverLifetime { get; private set; } = new();

    /// <summary>Постоянное ускорение в экранных координатах: X — вправо, Y — вверх.</summary>
    [DataField]
    public Vector2 ConstantForce { get; private set; }

    /// <summary>Сила по времени жизни, добавляется к скорости. Экранные координаты: X — вправо, Y — вверх.</summary>
    [DataField]
    public List<ParticleVector2CurveKey> ForceOverLifetime { get; private set; } = new();

    /// <summary>
    /// Смещение позиции по времени жизни без изменения скорости: подходит для завихрений.
    /// Экранные координаты: X — вправо, Y — вверх.
    /// </summary>
    [DataField]
    public List<ParticleVector2CurveKey> VelocityOverLifetime { get; private set; } = new();

    /// <summary>Снос вниз в мировых единицах в секунду, меняет позицию, а не скорость. Отрицательное значение поднимает частицы.</summary>
    [DataField]
    public float Gravity { get; private set; }

    /// <summary>Коэффициент экспоненциального торможения. 0 — без торможения.</summary>
    [DataField]
    public float Drag { get; private set; }

    /// <summary>Предел скорости в мировых единицах в секунду. 0 — без предела.</summary>
    [DataField]
    public float TerminalSpeed { get; private set; }

    /// <summary>Сила турбулентности в мировых единицах в секунду. 0 — выключена.</summary>
    [DataField]
    public float NoiseStrength { get; private set; }

    /// <summary>Скорость изменения поля шума: чем выше, тем быстрее дрожание.</summary>
    [DataField]
    public float NoiseFrequency { get; private set; } = 1f;

    /// <summary>Доля скорости эмиттера, которую получают новые частицы (0–1).</summary>
    [DataField]
    public float InheritVelocity { get; private set; }

    #endregion

    #region Вращение

    /// <summary>Начальный поворот спрайта частицы.</summary>
    [DataField]
    public Angle StartRotation { get; private set; }

    /// <summary>Случайный разброс начального поворота. 180 градусов — полностью случайный поворот.</summary>
    [DataField]
    public Angle StartRotationVariance { get; private set; }

    /// <summary>Скорость вращения в секунду.</summary>
    [DataField]
    public Angle RotationSpeed { get; private set; }

    /// <summary>Случайный разброс скорости вращения.</summary>
    [DataField]
    public Angle RotationSpeedVariance { get; private set; }

    /// <summary>Поворачивает спрайт по направлению скорости. Отменяет <see cref="StartRotation"/> и <see cref="RotationSpeed"/>.</summary>
    [DataField]
    public bool AlignToVelocity { get; private set; }

    #endregion

    #region Эмиссия

    /// <summary>Частиц в секунду. Не используется при <see cref="Burst"/>.</summary>
    [DataField]
    public float EmissionRate { get; private set; } = 20f;

    /// <summary>
    /// Множитель темпа эмиссии по времени работы эмиттера.
    /// При бесконечной длительности кривая проходится за первую секунду.
    /// </summary>
    [DataField]
    public List<ParticleFloatCurveKey> EmissionOverTime { get; private set; } = new();

    /// <summary>
    /// Максимум одновременно живых частиц эмиттера. Задаётся по пиковому количеству на экране,
    /// а не по числу частиц за всё время эффекта: лишний запас разрешает лишнюю симуляцию.
    /// </summary>
    [DataField]
    public int MaxCount { get; private set; } = 50;

    /// <summary>Выпускает <see cref="MaxCount"/> частиц сразу и останавливается.</summary>
    [DataField]
    public bool Burst { get; private set; }

    /// <summary>Всплески по расписанию. Сочетаются с непрерывной эмиссией.</summary>
    [DataField]
    public List<ParticleBurstData> Bursts { get; private set; } = new();

    /// <summary>Время работы эмиттера. 0 — бесконечно.</summary>
    [DataField]
    public TimeSpan Duration { get; private set; }

    #endregion

    #region Пространство и форма

    /// <summary>
    /// <c>true</c> — частицы живут в мировом пространстве и отстают от движущегося эмиттера.
    /// <c>false</c> — движутся вместе с эмиттером.
    /// </summary>
    [DataField]
    public bool WorldSpace { get; private set; } = true;

    /// <summary>Смещение точки появления частиц от эмиттера в мировых координатах.</summary>
    [DataField]
    public Vector2 SpawnOffset { get; private set; }

    /// <summary>Область появления частиц. Отрезок и треугольник поворачиваются по направлению эмиссии, прямоугольник — нет.</summary>
    [DataField]
    public ParticleEmissionShapeData Shape { get; private set; } = new();

    /// <summary>Раствор конуса эмиссии. 360 градусов — во все стороны.</summary>
    [DataField]
    public Angle SpreadAngle { get; private set; } = Angle.FromDegrees(360);

    /// <summary>Направление эмиссии. 0 — вверх по экрану.</summary>
    [DataField]
    public Angle EmitAngle { get; private set; }

    /// <summary>Откуда берётся направление эмиссии, если его не задали при запуске.</summary>
    [DataField]
    public ParticleEmissionDirectionMode DirectionMode { get; private set; }

    #endregion

    #region Дочерние эмиттеры

    /// <summary>Эффект, запускаемый в точке смерти каждой частицы.</summary>
    [DataField]
    public ProtoId<ParticleEffectPrototype>? SubEmitterOnDeath { get; private set; }

    /// <summary>Эффект, запускаемый в точке появления каждой частицы.</summary>
    [DataField]
    public ProtoId<ParticleEffectPrototype>? SubEmitterOnSpawn { get; private set; }

    #endregion

    /// <summary>
    /// Эмиттер без конечной длительности: сам не остановится, ему нужен владелец, который его выключит.
    /// </summary>
    public bool IsPersistent => IsPersistentWith(null);

    /// <summary>
    /// Проверяет <see cref="IsPersistent"/> с учётом переопределённых длительности и темпа эмиссии.
    /// </summary>
    public bool IsPersistentWith(ParticleRuntimeOverrides? overrides)
    {
        var duration = overrides?.Duration ?? Duration;
        var emissionRate = overrides?.EmissionRate ?? EmissionRate;
        return !Burst && duration <= TimeSpan.Zero && emissionRate > 0f;
    }
}
