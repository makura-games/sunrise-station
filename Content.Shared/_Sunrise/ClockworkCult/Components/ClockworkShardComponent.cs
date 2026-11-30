using Content.Shared._Sunrise.Effects;
using Content.Shared._Sunrise.ItemEnchant;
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

    /// <summary>Энергия ЭМИ базовой реконструкции.</summary>
    [DataField]
    public float HumanoidEmpEnergy = 50000f;

    /// <summary>Длительность ЭМИ реконструкции.</summary>
    [DataField]
    public TimeSpan HumanoidEmpDuration = TimeSpan.FromSeconds(5);

    /// <summary>Длительность паралича реконструкции.</summary>
    [DataField]
    public TimeSpan HumanoidParalyzeDuration = TimeSpan.FromSeconds(5);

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

    /// <summary>
    /// Реагент стимулятора для вылеченных реконструкцией культистов.
    /// </summary>
    [DataField]
    public ProtoId<ReagentPrototype> EpinephrineReagent = "Epinephrine";

    /// <summary>
    /// Количество <see cref="EpinephrineReagent"/> для каждого вылеченного культиста.
    /// </summary>
    [DataField]
    public FixedPoint2 EpinephrineAmount = FixedPoint2.New(5);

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
    public float EmpRange = 4f;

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
    public float EmpLightRange = 6f;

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
    public float ReconstructRadius = 4f;

    /// <summary>
    /// Лечение механического урона живых культистов рядом при реконструкции.
    /// </summary>
    [DataField]
    public float ReconstructBruteHeal = 40f;

    /// <summary>
    /// Лечение ожогового урона живых культистов рядом при реконструкции.
    /// </summary>
    [DataField]
    public float ReconstructBurnHeal = 40f;
}
