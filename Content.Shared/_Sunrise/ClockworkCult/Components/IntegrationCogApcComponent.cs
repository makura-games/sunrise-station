using Robust.Shared.Audio;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared._Sunrise.ClockworkCult.Components;

[RegisterComponent, AutoGenerateComponentPause]
public sealed partial class IntegrationCogApcComponent : Component
{
    /// <summary>
    /// Энергия культа за один импульс откачки.
    /// </summary>
    [DataField]
    public int PowerPerPulse = 1;

    /// <summary>
    /// Время следующей откачки энергии.
    /// </summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan NextPulse = TimeSpan.Zero;

    /// <summary>
    /// Интервал импульсов.
    /// </summary>
    [DataField]
    public TimeSpan PulseInterval = TimeSpan.FromSeconds(1);

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan NextWhoosh = TimeSpan.Zero;

    /// <summary>
    /// Минимальный заряд станционной батареи (25%), ниже которого откачка прекращается.
    /// </summary>
    [DataField]
    public float SiphonThreshold = 0.25f;

    /// <summary>
    /// Энергия батареи APC, расходуемая за шаг откачки.
    /// </summary>
    [DataField]
    public float EnergyDrain = 200f;

    /// <summary>
    /// Прототип эффекта пара при сбросе.
    /// </summary>
    [DataField]
    public EntProtoId SteamEffectPrototype = "SunriseEffectClockworkSteam";

    [DataField]
    public SoundSpecifier? WhooshSound = new SoundPathSpecifier("/Audio/_Sunrise/ClockworkCult/steam_whoosh.ogg");

    [DataField]
    public SoundSpecifier? InstallSound = new SoundPathSpecifier("/Audio/_Sunrise/ClockworkCult/integration_cog_install.ogg");

    [DataField]
    public SoundSpecifier? PrySound = new SoundPathSpecifier("/Audio/Items/deconstruct.ogg");
}

/// <summary>
/// Маркер шестерни интеграции, устанавливаемой в APC.
/// </summary>
[RegisterComponent]
public sealed partial class IntegrationCogItemComponent : Component
{
}
