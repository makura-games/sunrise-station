using Content.Shared._Sunrise.WorldConversion;
using Content.Shared._Sunrise.Mech;
using Content.Shared.EntityEffects;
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
    /// <summary>Снимок профиля воздействия на гуманоидов из источника волны.</summary>
    [DataField]
    public ProtoId<EntityEffectPrototype> ReconstructionPenalty = "SunriseClockworkReconstructionPenalty";

    /// <summary>Снимок профиля обращения мехов из источника волны.</summary>
    [DataField]
    public ProtoId<MechConversionPrototype>? ReconstructionMechConversion;

    /// <summary>
    /// Начальный и конечный масштаб спрайта (0.1x, как в DM).
    /// </summary>
    [DataField, AutoNetworkedField]
    public float MinScale = 0.1f;

    /// <summary>
    /// Пиковый масштаб спрайта после расширения.
    /// </summary>
    [DataField, AutoNetworkedField]
    public float MaxScale = 3.7f;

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
    public float Radius = 5.5f;

    /// <summary>
    /// Карта конверсии мира при срабатывании волны.
    /// </summary>
    [DataField]
    public ProtoId<WorldConversionMapPrototype> ConversionMap = "ClockworkWorldConversion";

    /// <summary>Снимок цепочки эффектов области источника волны.</summary>
    [DataField]
    public ProtoId<EntityEffectPrototype> ReconstructionEffect = "SunriseClockworkShardReconstruction";
}
