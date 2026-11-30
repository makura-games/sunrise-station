using Content.Shared.Alert;
using Content.Shared.Damage;
using Content.Shared.Tools;
using Robust.Shared.Audio;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared._Sunrise.ClockworkCult.Components;

/// <summary>
/// Хранит завод когскараба, зарядку у маяка, урон при разрядке, состояние индикатора и связь с фабрикатором.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(raiseAfterAutoHandleState: true, fieldDeltas: true), AutoGenerateComponentPause]
public sealed partial class CogscarabComponent : Component
{
    /// <summary>Доля завода для предупреждения.</summary>
    [DataField]
    public float LowWindUpThreshold = 0.5f;

    /// <summary>Интервал изменения завода.</summary>
    [DataField]
    public TimeSpan WindUpTickInterval = TimeSpan.FromSeconds(1);

    /// <summary>
    /// Укрытие под мебелью; состояние определяет глубину отрисовки на клиенте.
    /// </summary>
    [DataField, AutoNetworkedField]
    public bool Hidden;

    [DataField]
    public EntProtoId HideActionPrototype = "SunriseActionCogscarabHide";

    [DataField]
    public EntityUid? HideAction;

    /// <summary>
    /// Переключаемое действие поиска ближайшего действующего маяка.
    /// </summary>
    [DataField]
    public EntProtoId RechargeGuidanceActionPrototype = "SunriseActionCogscarabFindBeacon";

    [DataField]
    public EntityUid? RechargeGuidanceAction;

    /// <summary>
    /// Максимальный завод в секундах (Paradise CLOCK_MAX_WIND_UP_TIMER = 150).
    /// </summary>
    [DataField]
    public float MaxWindUpSeconds = 150f;

    /// <summary>
    /// Текущий оставшийся завод в секундах.
    /// </summary>
    [DataField]
    public float WindUpSeconds = 150f;

    /// <summary>
    /// Радиус в тайлах, в котором активный маяк подзаряжает когскараба.
    /// </summary>
    [DataField]
    public float BeaconRange = 5f;

    /// <summary>
    /// Секунды завода, восстанавливаемые за секунду рядом с активным маяком.
    /// </summary>
    [DataField]
    public float BeaconWindUpRate = 10f;

    /// <summary>
    /// Урон за секунду при нулевом заводе.
    /// </summary>
    [DataField]
    public DamageSpecifier ZeroWindUpDamage = new() { DamageDict = { ["Blunt"] = 2f } };

    /// <summary>
    /// Длительность DoAfter ручного завода в секундах.
    /// </summary>
    [DataField]
    public float WindUpDuration = 3f;

    /// <summary>
    /// Качество инструмента для завода когскараба вместо голых рук.
    /// </summary>
    [DataField]
    public ProtoId<ToolQualityPrototype> AnchoringQuality = "Anchoring";

    /// <summary>
    /// Звук завода когскараба.
    /// </summary>
    [DataField]
    public SoundSpecifier? RatchetSound = new SoundPathSpecifier("/Audio/Items/ratchet.ogg");

    /// <summary>
    /// Прототип индикатора уровня завода когскараба.
    /// </summary>
    [DataField]
    public ProtoId<AlertPrototype> WindUpAlertId = "SunriseCogscarabWindUp";

    /// <summary>
    /// Фабрикатор, создавший скарабея; ссылка сохраняется вместе со списком занятых слотов.
    /// </summary>
    [DataField]
    public EntityUid? Fabricator;

    /// <summary>
    /// Показано ли предупреждение о заводе ниже 50%.
    /// </summary>
    public bool LowWindUpWarned;

    /// <summary>
    /// Последний показанный уровень индикатора для исключения лишних вызовов ShowAlert.
    /// </summary>
    public short LastAlertSeverity;

    /// <summary>
    /// Время следующего шага расхода или восстановления завода.
    /// </summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan NextTick;
}
