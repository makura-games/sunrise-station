using Content.Shared.Damage;
using Robust.Shared.Audio;
using Robust.Shared.GameStates;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared._Sunrise.ClockworkCult.Components;

/// <summary>
/// Pinion airlock door that shocks and repels non-cultists attempting to breach it.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentPause]
public sealed partial class PinionDoorComponent : Component
{
    /// <summary>
    /// Electric shock damage inflicted upon unauthorized intruders.
    /// </summary>
    [DataField]
    public DamageSpecifier ShockDamage = new()
    {
        DamageDict = { { "Heat", 10 } }
    };

    /// <summary>
    /// Duration in seconds for which intruders are paralyzed upon contact.
    /// </summary>
    [DataField]
    public float ParalyzeTime = 2.0f;

    /// <summary>
    /// Cooldown between shock/stun triggers to prevent stunlock and animation spam.
    /// </summary>
    [DataField]
    public TimeSpan ShockCooldown = TimeSpan.FromSeconds(2.5);

    /// <summary>
    /// Next timestamp when this airlock may shock an unauthorized user.
    /// </summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan NextShockTime = TimeSpan.Zero;

    [DataField]
    public SoundSpecifier? ShockSound = new SoundPathSpecifier("/Audio/Items/Defib/defib_zap.ogg");
}
