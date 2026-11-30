using Content.Shared._Sunrise.WorldConversion;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.Damage;
using Content.Shared.Maps;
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
    public float BloodRestoreAmount = 10f;

    /// <summary>
    /// Количество энергии культа, генерируемое за каждый импульс маяка.
    /// </summary>
    [DataField]
    public int PowerPerPulse = 10;

    /// <summary>
    /// Количество лечения, применяемое к союзным культистам в радиусе за импульс.
    /// </summary>
    [DataField]
    public DamageSpecifier HealAmount = new();

    /// <summary>
    /// Радиус ауры исцеления маяка.
    /// </summary>
    [DataField]
    public float Range = 5.0f;

    /// <summary>
    /// Время следующего импульса маяка.
    /// </summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan NextPulse = TimeSpan.Zero;

    /// <summary>
    /// Интервал между импульсами маяка.
    /// </summary>
    [DataField]
    public TimeSpan PulseInterval = TimeSpan.FromSeconds(2);

    /// <summary>
    /// Вероятность обращения соседнего тайла пола в латунь за импульс.
    /// </summary>
    [DataField]
    public float TileConversionChance = 0.2f;

    /// <summary>
    /// Радиус конвертации полов вокруг маяка (в тайлах).
    /// </summary>
    [DataField]
    public int TileConversionRadius = 5;

    /// <summary>
    /// Идентификатор целевого тайла для обращения пола.
    /// </summary>
    [DataField]
    public ProtoId<ContentTileDefinition> TargetTileId = "FloorBrass";

    /// <summary>
    /// Карта конверсии мира, используемая маяком для обращения соседних полов и спавна эффекта.
    /// </summary>
    [DataField]
    public ProtoId<WorldConversionMapPrototype> ConversionMap = "ClockworkWorldConversion";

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
