using Content.Shared._Sunrise.Effects;
using Content.Shared.EntityEffects;
using Content.Shared._Sunrise.ItemEnchant;
using Content.Shared._Sunrise.Mech;
using Content.Shared._Sunrise.WorldConversion;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.FixedPoint;
using Robust.Shared.Audio;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared._Sunrise.ClockworkCult.Components;

/// <summary>
/// Маркер странного латунного осколка, который можно зачаровать и раздавить ради эффектов Ратвара.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class ClockworkShardComponent : Component
{
    /// <summary>Вид сильной ЭМИ-волны.</summary>
    [DataField]
    public SunriseEmpVisualProfile StrongEmpVisual = new() { TrailWidth = 1.8f, Speed = 17f, Opacity = 0.90f };

    /// <summary>Вид слабой ЭМИ-волны.</summary>
    [DataField]
    public SunriseEmpVisualProfile LightEmpVisual = new() { TrailWidth = 1.3f, Speed = 22f, Opacity = 0.72f };

    /// <summary>Эффекты реконструкции для незащищённых гуманоидов и их инвентаря.</summary>
    [DataField]
    public ProtoId<EntityEffectPrototype> ReconstructionPenalty = "SunriseClockworkReconstructionPenalty";

    /// <summary>Профиль обращения мехов; отсутствие сохраняет мехи и их пилотов без изменений.</summary>
    [DataField]
    public ProtoId<MechConversionPrototype>? ReconstructionMechConversion;

    /// <summary>
    /// Идентификатор чар ЭМИ при раздавливании осколка.
    /// </summary>
    [DataField]
    public ProtoId<ItemEnchantPrototype> EmpEnchant = "ClockworkEnchantShardEmp";

    /// <summary>
    /// Идентификатор чар купола стазиса при раздавливании осколка.
    /// </summary>
    [DataField]
    public ProtoId<ItemEnchantPrototype> TimeEnchant = "ClockworkEnchantShardTime";

    /// <summary>
    /// Идентификатор чар волны реконструкции при раздавливании осколка.
    /// </summary>
    [DataField]
    public ProtoId<ItemEnchantPrototype> ReconstructEnchant = "ClockworkEnchantShardReconstruct";

    /// <summary>
    /// Прототип голема при возрождении мёртвого культиста осколком.
    /// </summary>
    [DataField]
    public EntProtoId GolemPrototype = "SunriseMobClockworkGolem";

    /// <summary>
    /// Прототип купола стазиса, создаваемого чарами остановки времени.
    /// </summary>
    [DataField]
    public EntProtoId TimeDomePrototype = "SunriseClockworkTimeStopDome";

    /// <summary>
    /// Прототип визуального эффекта чар реконструкции.
    /// </summary>
    [DataField]
    public EntProtoId ReconstructVisualPrototype = "SunriseEffectReconstruct";

    /// <summary>
    /// Карта конверсии мира для чар реконструкции.
    /// </summary>
    [DataField]
    public ProtoId<WorldConversionMapPrototype> ConversionMap = "ClockworkWorldConversion";

    /// <summary>Цепочка эффектов области после расширения волны.</summary>
    [DataField]
    public ProtoId<EntityEffectPrototype> ReconstructionEffect = "SunriseClockworkShardReconstruction";

    /// <summary>
    /// Звук раздавливания осколка в руке.
    /// </summary>
    [DataField]
    public SoundSpecifier ShatterSound = new SoundCollectionSpecifier("WindowShatter");

    /// <summary>
    /// Звук срабатывания волны реконструкции.
    /// </summary>
    [DataField]
    public SoundSpecifier ReconstructSound = new SoundPathSpecifier("/Audio/_Sunrise/ClockworkCult/reconstruct.ogg");

    /// <summary>
    /// Звук возрождения мёртвого культиста големом.
    /// </summary>
    [DataField]
    public SoundSpecifier ReviveSound = new SoundPathSpecifier("/Audio/_Sunrise/ClockworkCult/invoke_general.ogg");

    /// <summary>
    /// Радиус сильного внутреннего ЭМИ при раздавливании зачарованного осколка.
    /// </summary>
    [DataField]
    public float EmpRange = 5.5f;

    /// <summary>
    /// Энергия, поглощаемая сильным внутренним ЭМИ осколка.
    /// </summary>
    [DataField]
    public float EmpEnergy = 10000f;

    /// <summary>
    /// Длительность отключения электроники сильным внутренним ЭМИ.
    /// </summary>
    [DataField]
    public TimeSpan EmpDisableDuration = TimeSpan.FromSeconds(15);

    /// <summary>
    /// Радиус слабого внешнего ЭМИ при раздавливании зачарованного осколка.
    /// </summary>
    [DataField]
    public float EmpLightRange = 7.5f;

    /// <summary>
    /// Энергия, поглощаемая слабым внешним ЭМИ осколка.
    /// </summary>
    [DataField]
    public float EmpLightEnergy = 3000f;

    /// <summary>
    /// Длительность отключения электроники слабым внешним ЭМИ.
    /// </summary>
    [DataField]
    public TimeSpan EmpLightDisableDuration = TimeSpan.FromSeconds(8);

    /// <summary>
    /// Радиус конверсии мира и лечения при реконструкции.
    /// </summary>
    [DataField]
    public float ReconstructRadius = 5.5f;
}
