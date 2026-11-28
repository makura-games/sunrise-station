using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared._Sunrise.ClockworkCult.Components;

/// <summary>
/// Компонент Ковчега Правосудия — врат призыва Ратвара.
/// Хранит таймер обратного отсчёта, динамические пороги стадий, тики эффектов, срыв и фазу прорыва.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true), AutoGenerateComponentPause]
public sealed partial class ArkOfClockworkJusticarComponent : Component
{
    /// <summary>
    /// Время завершения основного обратного отсчёта и начала прорыва Ратвара.
    /// </summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoNetworkedField, AutoPausedField]
    public TimeSpan CountdownEnd;

    /// <summary>
    /// Общая длительность ритуала призыва (по умолчанию 180 секунд).
    /// </summary>
    [DataField, AutoNetworkedField]
    public TimeSpan CountdownDuration = TimeSpan.FromSeconds(180);

    /// <summary>
    /// Доля прогресса обратного отсчёта для перехода на 2-ю стадию Ковчега.
    /// </summary>
    [DataField]
    public float Stage2ProgressThreshold = 1f / 3f;

    /// <summary>
    /// Доля прогресса обратного отсчёта для перехода на 3-ю стадию Ковчега.
    /// </summary>
    [DataField]
    public float Stage3ProgressThreshold = 2f / 3f;

    /// <summary>
    /// Время следующего пульса лечения и конверсии Ковчега.
    /// </summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan NextPulse = TimeSpan.Zero;

    /// <summary>
    /// Интервал между пульсами Ковчега (5 секунд).
    /// </summary>
    [DataField]
    public TimeSpan PulseInterval = TimeSpan.FromSeconds(5);

    /// <summary>
    /// Радиус пульса Ковчега (8 тайлов).
    /// </summary>
    [DataField]
    public float PulseRange = 8f;

    /// <summary>
    /// Время следующего активного тика Ковчега (прирост энергии и разборка стен).
    /// </summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan NextEffectTick = TimeSpan.Zero;

    /// <summary>
    /// Интервал активного тика Ковчега.
    /// </summary>
    [DataField]
    public TimeSpan EffectTickInterval = TimeSpan.FromSeconds(1);

    /// <summary>
    /// Пассивный прирост энергии культа за один тик Ковчега.
    /// </summary>
    [DataField]
    public int PowerPerTick = 10;

    /// <summary>
    /// Радиус разборки обычных стен вокруг Ковчега в тайлах.
    /// </summary>
    [DataField]
    public int WallDismantleRadius = 2;

    /// <summary>
    /// Текущая стадия активации Ковчега (1, 2 или 3).
    /// </summary>
    [DataField, AutoNetworkedField]
    public ClockworkArkStage ActivationStage;

    /// <summary>
    /// Фактическое начало заключительной стадии обратного отсчёта.
    /// </summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan OpeningStartTime;

    /// <summary>
    /// Находится ли Ковчег в состоянии срыва перед взрывом (задержка 2.7 секунды).
    /// </summary>
    [DataField, AutoNetworkedField]
    public bool Disrupting;

    /// <summary>
    /// Задержка между разрушением Ковчега и взрывом с откатом.
    /// </summary>
    [DataField]
    public TimeSpan DisruptionDelay = TimeSpan.FromSeconds(2.7);

    /// <summary>
    /// Время, когда произойдёт финальный взрыв сорванного Ковчега.
    /// </summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan DisruptionExplosionTime = TimeSpan.Zero;

    /// <summary>
    /// Runtime-флаг защиты от повторного срабатывания взрыва до завершения удаления.
    /// </summary>
    public bool DisruptionFinished;

    /// <summary>
    /// Идёт ли финальная 12.5-секундная фаза прорыва Ратвара (Ковчег неуязвим).
    /// </summary>
    [DataField, AutoNetworkedField]
    public bool Breaching;

    /// <summary>
    /// Длительность финальной фазы прорыва.
    /// </summary>
    [DataField]
    public TimeSpan BreachDuration = TimeSpan.FromSeconds(12.5);

    /// <summary>
    /// Время начала финальной фазы прорыва (для клиентской анимации).
    /// </summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoNetworkedField, AutoPausedField]
    public TimeSpan BreachStartTime = TimeSpan.Zero;

    /// <summary>
    /// Время завершения фазы прорыва и пробуждения Ратвара.
    /// </summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan BreachEndTime = TimeSpan.Zero;

    /// <summary>
    /// Радиус моментальной конверсии окружения при пробуждении Ратвара.
    /// </summary>
    [DataField]
    public float AwakeningConversionRadius = 12f;

    /// <summary>
    /// Прототип визуального эффекта появления Ратвара, запускаемого в конце фазы прорыва.
    /// </summary>
    [DataField]
    public EntProtoId RatvarSpawnEffectPrototype = "SunriseRatvarSpawnEffect";

    /// <summary>
    /// За сколько секунд до окончания прорыва запускается анимация появления Ратвара.
    /// </summary>
    [DataField]
    public TimeSpan SpawnEffectLeadTime = TimeSpan.FromSeconds(3.5);

    /// <summary>
    /// Runtime-флаг, что эффект появления Ратвара уже был запущен в текущей фазе прорыва.
    /// </summary>
    public bool SpawnEffectSpawned;

    /// <summary>
    /// Прототип пробуждённого Ратвара, появляющегося после прорыва.
    /// </summary>
    [DataField]
    public EntProtoId RatvarPrototype = "SunriseRatvarJusticiar";

    /// <summary>
    /// Завершён ли призыв и пробудился ли Ратвар.
    /// </summary>
    [DataField, AutoNetworkedField]
    public bool SummonComplete;

    /// <summary>
    /// Активный зацикленный аудиопоток текущей стадии Ковчега.
    /// </summary>
    public EntityUid? StageAudioStream;

    /// <summary>
    /// Активный аудиопоток пульса Ковчега (для исключения наложения звуков).
    /// </summary>
    public EntityUid? PulseAudioStream;

    /// <summary>
    /// Активный аудиопоток финальной фазы прорыва (ratvar_rises.ogg).
    /// </summary>
    public EntityUid? BreachAudioStream;
}
