using Robust.Shared.Audio;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared._Sunrise.ClockworkCult.Components;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentPause]
public sealed partial class IntegrationCogApcComponent : Component
{
    /// <summary>Минимальная задержка сброса пара.</summary>
    [DataField]
    public TimeSpan WhooshMinInterval = TimeSpan.FromSeconds(60);

    /// <summary>Максимальная задержка сброса пара, включительно.</summary>
    [DataField]
    public TimeSpan WhooshMaxInterval = TimeSpan.FromSeconds(120);

    /// <summary>Время извлечения шестерни в секундах.</summary>
    [DataField]
    public float PryCogDurationSeconds = 8f;

    /// <summary>Качество инструмента для извлечения.</summary>
    [DataField]
    public ProtoId<Content.Shared.Tools.ToolQualityPrototype> PryingQuality = "Prying";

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
    public SoundSpecifier? WhooshSound = new SoundPathSpecifier("/Audio/_Sunrise/ClockworkCult/steam_whoosh.ogg", AudioParams.Default.WithVolume(-26f).WithMaxDistance(5f));

    [DataField]
    public SoundSpecifier? InstallSound = new SoundPathSpecifier("/Audio/_Sunrise/ClockworkCult/integration_cog_install.ogg");

    [DataField]
    public SoundSpecifier? PrySound = new SoundPathSpecifier("/Audio/Items/crowbar.ogg");
}

/// <summary>
/// Маркер шестерни интеграции, устанавливаемой в APC.
/// </summary>
[RegisterComponent]
public sealed partial class IntegrationCogItemComponent : Component
{
    /// <summary>Длительность вскрытия крышки до установки.</summary>
    [DataField]
    public TimeSpan SliceCoverDuration = TimeSpan.FromSeconds(4);

    /// <summary>Длительность установки шестерни.</summary>
    [DataField]
    public TimeSpan InstallCogDuration = TimeSpan.FromSeconds(7);

    /// <summary>Звук вскрытия крышки.</summary>
    [DataField]
    public SoundSpecifier SliceCoverSound = new SoundPathSpecifier("/Audio/Items/crowbar.ogg");

    /// <summary>Звук начала установки.</summary>
    [DataField]
    public SoundSpecifier ClickSound = new SoundPathSpecifier("/Audio/Machines/button.ogg");

}
