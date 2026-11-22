using Robust.Shared.Audio;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared._Sunrise.ClockworkCult.Components;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, AutoGenerateComponentPause]
public sealed partial class IntegrationCogApcComponent : Component
{
    /// <summary>
    /// Clockwork power siphoned per pulse.
    /// </summary>
    [DataField, AutoNetworkedField]
    public int PowerPerPulse = 1;

    /// <summary>
    /// Next time power is siphoned.
    /// </summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan NextPulse = TimeSpan.Zero;

    /// <summary>
    /// Pulse interval.
    /// </summary>
    [DataField]
    public TimeSpan PulseInterval = TimeSpan.FromSeconds(1);

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan NextWhoosh = TimeSpan.Zero;

    /// <summary>
    /// Minimum station power charge threshold (25%) below which siphoning pauses.
    /// </summary>
    [DataField]
    public float SiphonThreshold = 0.25f;

    /// <summary>
    /// Amount of station APC battery power drained per siphon tick.
    /// </summary>
    [DataField]
    public float EnergyDrain = 200f;

    /// <summary>
    /// Steam effect prototype spawned on whoosh.
    /// </summary>
    [DataField]
    public EntProtoId SteamEffectPrototype = "SunriseEffectClockworkSteam";

    /// <summary>
    /// Dropped item prototype when pried.
    /// </summary>
    [DataField]
    public EntProtoId CogItemPrototype = "SunriseIntegrationCog";

    [DataField]
    public SoundSpecifier? WhooshSound = new SoundPathSpecifier("/Audio/_Sunrise/ClockworkCult/steam_whoosh.ogg");

    [DataField]
    public SoundSpecifier? InstallSound = new SoundPathSpecifier("/Audio/_Sunrise/ClockworkCult/integration_cog_install.ogg");

    [DataField]
    public SoundSpecifier? PrySound = new SoundPathSpecifier("/Audio/Items/deconstruct.ogg");
}

/// <summary>
/// Marker component identifying an integration cog item that can be installed into an APC.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class IntegrationCogItemComponent : Component
{
}
