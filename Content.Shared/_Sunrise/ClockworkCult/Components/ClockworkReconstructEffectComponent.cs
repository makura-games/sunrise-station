using Content.Shared._Sunrise.WorldConversion;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.FixedPoint;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared._Sunrise.ClockworkCult.Components;

/// <summary>
/// Хранит визуальное состояние расширения и сжатия волны реконструкции Ратвара и запускает отложенные
/// конверсию мира, лечение и обращение силиконов после расширения.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, AutoGenerateComponentPause]
public sealed partial class ClockworkReconstructEffectComponent : Component
{
    /// <summary>Снимок энергии ЭМИ источника.</summary>
    [DataField]
    public float HumanoidEmpEnergy = 50000f;

    /// <summary>Снимок длительности ЭМИ источника.</summary>
    [DataField]
    public TimeSpan HumanoidEmpDuration = TimeSpan.FromSeconds(5);

    /// <summary>Снимок паралича источника.</summary>
    [DataField]
    public TimeSpan HumanoidParalyzeDuration = TimeSpan.FromSeconds(5);

    /// <summary>
    /// Начальный и конечный масштаб спрайта (0.1x, как в DM).
    /// </summary>
    [DataField, AutoNetworkedField]
    public float MinScale = 0.1f;

    /// <summary>
    /// Пиковый масштаб спрайта после расширения.
    /// </summary>
    [DataField, AutoNetworkedField]
    public float MaxScale = 3.0f;

    /// <summary>
    /// Длительность расширения до срабатывания эффекта волны.
    /// </summary>
    [DataField, AutoNetworkedField]
    public TimeSpan ExpandDuration = TimeSpan.FromSeconds(2);

    /// <summary>
    /// Длительность сжатия после срабатывания волны.
    /// </summary>
    [DataField, AutoNetworkedField]
    public TimeSpan ContractDuration = TimeSpan.FromSeconds(2);

    /// <summary>
    /// Серверное время создания волны.
    /// </summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoNetworkedField, AutoPausedField]
    public TimeSpan SpawnTime = TimeSpan.Zero;

    /// <summary>
    /// Серверное время срабатывания реконструкции.
    /// </summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan TriggerTime = TimeSpan.Zero;

    /// <summary>
    /// Сработал ли эффект волны (по умолчанию true для чисто визуальных сущностей).
    /// </summary>
    [DataField]
    public bool Triggered = true;

    /// <summary>
    /// Культист, вызвавший волну, если известен.
    /// </summary>
    [ViewVariables]
    public EntityUid? User;

    /// <summary>
    /// Радиус конверсии и лечения волны.
    /// </summary>
    [DataField]
    public float Radius = 4f;

    /// <summary>
    /// Карта конверсии мира при срабатывании волны.
    /// </summary>
    [DataField]
    public ProtoId<WorldConversionMapPrototype> ConversionMap = "ClockworkWorldConversion";

    /// <summary>
    /// Лечение механического урона живых культистов в радиусе.
    /// </summary>
    [DataField]
    public float BruteHeal = 40f;

    /// <summary>
    /// Лечение ожогового урона живых культистов в радиусе.
    /// </summary>
    [DataField]
    public float BurnHeal = 40f;

    /// <summary>
    /// Реагент стимулятора, вводимый живым культистам в радиусе.
    /// </summary>
    [DataField]
    public ProtoId<ReagentPrototype> EpinephrineReagent = "Epinephrine";

    /// <summary>
    /// Количество <see cref="EpinephrineReagent"/>, вводимое живым культистам в радиусе.
    /// </summary>
    [DataField]
    public FixedPoint2 EpinephrineAmount = FixedPoint2.New(5);
}
