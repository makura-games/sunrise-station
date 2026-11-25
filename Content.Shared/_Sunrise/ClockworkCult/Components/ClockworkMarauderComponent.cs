using Robust.Shared.Audio;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared._Sunrise.ClockworkCult.Components;

/// <summary>
/// Clockwork marauder construct with a frontal shield, damage force threshold, disarm stamina strike, and fallen armor loot.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class ClockworkMarauderComponent : Component
{
    /// <summary>
    /// Base frontal deflection chance for energy/hitscan attacks (0..1).
    /// </summary>
    [DataField, AutoNetworkedField]
    public float EnergyReflectChance = 0.30f;

    /// <summary>
    /// Minimum positive damage required to harm the marauder; smaller hits are ignored.
    /// </summary>
    [DataField, AutoNetworkedField]
    public float ForceThreshold = 8f;

    /// <summary>
    /// Stamina damage inflicted on living non-cultists when disarmed by a marauder.
    /// </summary>
    [DataField, AutoNetworkedField]
    public float DisarmStaminaDamage = 25f;

    /// <summary>
    /// Loot entity spawned when the marauder is destroyed.
    /// </summary>
    [DataField]
    public EntProtoId FallenArmorPrototype = "SunriseFallenArmor";

    /// <summary>
    /// Sound played when an energy or stamina projectile is deflected.
    /// </summary>
    [DataField]
    public SoundSpecifier? EnergyReflectSound = new SoundPathSpecifier("/Audio/_Sunrise/ClockworkCult/searwall.ogg");

    /// <summary>
    /// Sound played when a ballistic projectile is deflected.
    /// </summary>
    [DataField]
    public SoundSpecifier? BallisticReflectSound = new SoundCollectionSpecifier("armor_ricochet");

    /// <summary>
    /// Sound played when a marauder delivers a stamina disarm strike.
    /// </summary>
    [DataField]
    public SoundSpecifier? DisarmSound = new SoundPathSpecifier("/Audio/_Sunrise/ClockworkCult/clash.ogg");
}
