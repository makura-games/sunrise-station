using Content.Shared.NPC.Prototypes;
using Content.Shared.Whitelist;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared._Sunrise.TimeDilation;

/// <summary>Задаёт круглое поле замедления, его множители и иммунитеты целей.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, AutoGenerateComponentPause]
public sealed partial class TimeDilationFieldComponent : Component
{
    /// <summary>Целевой радиус в мировых тайлах. Для перехода к новому радиусу используется <see cref="SharedTimeDilationSystem.SetFieldRadius"/>.</summary>
    [DataField(required: true), AutoNetworkedField]
    public float Radius;

    /// <summary>Сколько времени поле расширяется от нуля после появления.</summary>
    [DataField, AutoNetworkedField]
    public TimeSpan GrowDuration;

    /// <summary>Постоянная скорость расширения в тайлах в секунду. При положительном значении заменяет GrowDuration.</summary>
    [DataField, AutoNetworkedField]
    public float ExpansionSpeed;

    /// <summary>Сколько времени поле сжимается до нуля перед удалением через TimedDespawn.</summary>
    [DataField, AutoNetworkedField]
    public TimeSpan ShrinkDuration;

    /// <summary>Множитель скорости движения по полу и в невесомости.</summary>
    [DataField]
    public float MovementSpeedMultiplier = 1f;

    /// <summary>Множитель частоты ближних атак.</summary>
    [DataField]
    public float AttackRateMultiplier = 1f;

    /// <summary>Множитель скорости снарядов, бросков, лучей и активных таймеров внутри поля.</summary>
    [DataField]
    public float ProjectileSpeedMultiplier = 1f;

    /// <summary>Множитель скорости подключённых локальных процессов, включая физиологию, действия и перезарядку.</summary>
    [DataField]
    public float ProcessSpeedMultiplier = 1f;

    /// <summary>Множитель скорости воспроизведения позиционных звуков с источником внутри поля. Ноль ставит звук на паузу.</summary>
    [DataField, AutoNetworkedField]
    public float AudioSpeedMultiplier = 1f;

    /// <summary>Иммунитет к замедлению движения, ближних атак и локальных процессов.</summary>
    [DataField]
    public TimeDilationFieldImmunity? MovementImmunity;

    /// <summary>Иммунитет к замедлению бросков, выстрелов и их таймеров.</summary>
    [DataField]
    public TimeDilationFieldImmunity? ProjectileImmunity;

    /// <summary>Сущность, с которой поле снимает вклад в движение, атаки, снаряды и процессы.</summary>
    public EntityUid? ImmuneEntity;

    /// <summary>Проверять круг по координатам целей и на больших радиусах искать их по компонентам.</summary>
    [DataField]
    public bool UseComponentLookup;

    /// <summary>Интервал поиска целей с модификатором передвижения.</summary>
    [DataField]
    public TimeSpan UpdateInterval = TimeSpan.FromSeconds(0.05);

    /// <summary>Срок действия вклада между обновлениями. При обнаружении выхода вклад снимается сразу.</summary>
    [DataField]
    public TimeSpan RefreshDuration = TimeSpan.FromSeconds(0.25);

    /// <summary>Идентификатор шейдера поля. Значение null выключает отрисовку.</summary>
    [DataField, AutoNetworkedField]
    public string? Shader;

    /// <summary>Основной цвет, передаваемый шейдеру поля.</summary>
    [DataField, AutoNetworkedField]
    public Color ShaderColor = Color.White;

    /// <summary>Общая непрозрачность, передаваемая шейдеру поля.</summary>
    [DataField, AutoNetworkedField]
    public float ShaderOpacity = 1f;

    /// <summary>Множитель размера геометрии, оставляющий место для свечения за границей поля.</summary>
    [DataField, AutoNetworkedField]
    public float ShaderPadding = 1f;

    /// <summary>Нужна ли шейдеру копия кадра для преломления и других эффектов сцены.</summary>
    [DataField, AutoNetworkedField]
    public bool ShaderUsesScreenTexture;

    /// <summary>Начало жизни поля по игровому времени карты.</summary>
    [AutoNetworkedField, AutoPausedField]
    public TimeSpan StartTime;

    /// <summary>Срок удаления для клиентского визуала. Сервер берёт актуальный срок из TimedDespawn.</summary>
    [AutoNetworkedField, AutoPausedField]
    public TimeSpan? EndTime;

    /// <summary>Базовый радиус в момент начала перехода.</summary>
    [AutoNetworkedField]
    internal float RadiusFrom;

    /// <summary>Начало перехода к новому базовому радиусу.</summary>
    [AutoNetworkedField, AutoPausedField]
    internal TimeSpan RadiusChangeStart;

    /// <summary>Конец перехода к новому базовому радиусу. Значение null обозначает отсутствие перехода.</summary>
    [AutoNetworkedField, AutoPausedField]
    internal TimeSpan? RadiusChangeEnd;

    /// <summary>Следующее плановое обновление целей передвижения.</summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    internal TimeSpan NextUpdate;

    /// <summary>Радиус при последнем поиске целей передвижения. Изменение радиуса запускает поиск досрочно.</summary>
    internal float LastMovementRadius;

    /// <summary>Вклады, применённые по итогам предыдущего обновления.</summary>
    internal Dictionary<EntityUid, TimeDilationModifiers> AffectedTargets = new();

    /// <summary>Вклады текущего обновления. Словарь переиспользуется после обмена с <see cref="AffectedTargets"/>.</summary>
    internal Dictionary<EntityUid, TimeDilationModifiers> CurrentTargets = new();
}

/// <summary>Иммунитет действует при совпадении списка сущностей или любой из указанных фракций.</summary>
[DataDefinition]
public sealed partial class TimeDilationFieldImmunity
{
    [DataField]
    public EntityWhitelist? Whitelist;

    [DataField]
    public HashSet<ProtoId<NpcFactionPrototype>> Factions = new();
}
