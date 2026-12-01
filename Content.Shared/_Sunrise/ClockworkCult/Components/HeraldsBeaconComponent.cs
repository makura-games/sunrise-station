using Content.Shared.Chemistry.Reagent;
using Robust.Shared.Audio;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared._Sunrise.ClockworkCult.Components;

[RegisterComponent, AutoGenerateComponentPause]
public sealed partial class HeraldsBeaconComponent : Component
{
    /// <summary>Общий бюджет лечения животных за импульс.</summary>
    [DataField]
    public float AnimalHeal = 8f;

    /// <summary>Бюджет физического лечения боргов.</summary>
    [DataField]
    public float BorgBruteHeal = 5f;

    /// <summary>Бюджет термического лечения боргов.</summary>
    [DataField]
    public float BorgBurnHeal = 5f;

    /// <summary>Объём восстановления крови за импульс.</summary>
    [DataField]
    public float BloodRestoreAmount = 1f;

    /// <summary>
    /// Количество энергии культа, генерируемое за каждый импульс маяка.
    /// </summary>
    [DataField]
    public int PowerPerPulse = 5;

    /// <summary>
    /// Общий бюджет физического лечения людей за импульс.
    /// </summary>
    [DataField]
    public float HumanBruteHeal = 10f;

    /// <summary>Общий бюджет термического лечения людей за импульс.</summary>
    [DataField]
    public float HumanBurnHeal = 10f;

    /// <summary>
    /// Радиус ауры исцеления маяка.
    /// </summary>
    [DataField]
    public float Range = 5.0f;

    /// <summary>
    /// Время следующего импульса генерации энергии.
    /// </summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan NextPulse = TimeSpan.Zero;

    /// <summary>
    /// Интервал между импульсами генерации энергии.
    /// </summary>
    [DataField]
    public TimeSpan PulseInterval = TimeSpan.FromSeconds(2);

    /// <summary>
    /// Время следующего импульса лечения и очищения.
    /// </summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan NextHealPulse = TimeSpan.Zero;

    /// <summary>
    /// Интервал между импульсами лечения и очищения.
    /// </summary>
    [DataField]
    public TimeSpan HealInterval = TimeSpan.FromSeconds(6);

    /// <summary>
    /// Идентификатор реагента святой воды, выводимой из культистов поблизости.
    /// </summary>
    [DataField]
    public ProtoId<ReagentPrototype> HolyWaterReagent = "Holywater";

    /// <summary>
    /// Необязательный звук импульса маяка (по умолчанию отсутствует).
    /// </summary>
    [DataField]
    public SoundSpecifier? PulseSound;
}

[Serializable, NetSerializable]
public enum HeraldsBeaconLayers : byte
{
    Base,
}

[Serializable, NetSerializable]
public enum HeraldsBeaconVisuals : byte
{
    State,
}

[Serializable, NetSerializable]
public enum HeraldsBeaconVisualState : byte
{
    Off,
    On,
}
