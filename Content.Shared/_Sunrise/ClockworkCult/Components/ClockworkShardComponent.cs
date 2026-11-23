using Content.Shared._Sunrise.ItemEnchant;
using Content.Shared._Sunrise.WorldConversion;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.FixedPoint;
using Robust.Shared.Audio;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared._Sunrise.ClockworkCult.Components;

/// <summary>
/// Marks a strange brass shard that can be enchanted and crushed to unleash powerful Ratvarian effects.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class ClockworkShardComponent : Component
{
    /// <summary>
    /// Enchantment ID for triggering an EMP burst on shard crush.
    /// </summary>
    [DataField]
    public ProtoId<ItemEnchantPrototype> EmpEnchant = "ClockworkEnchantShardEmp";

    /// <summary>
    /// Enchantment ID for spawning a temporal stasis dome on shard crush.
    /// </summary>
    [DataField]
    public ProtoId<ItemEnchantPrototype> TimeEnchant = "ClockworkEnchantShardTime";

    /// <summary>
    /// Enchantment ID for triggering an area reconstruction wave on shard crush.
    /// </summary>
    [DataField]
    public ProtoId<ItemEnchantPrototype> ReconstructEnchant = "ClockworkEnchantShardReconstruct";

    /// <summary>
    /// Golem mob prototype spawned when reviving a dead cultist with a shard.
    /// </summary>
    [DataField]
    public EntProtoId GolemPrototype = "SunriseMobClockworkGolem";

    /// <summary>
    /// Temporal stasis dome entity prototype spawned by the time stop enchantment.
    /// </summary>
    [DataField]
    public EntProtoId TimeDomePrototype = "SunriseClockworkTimeStopDome";

    /// <summary>
    /// Visual effect entity spawned by the reconstruction enchantment.
    /// </summary>
    [DataField]
    public EntProtoId ReconstructVisualPrototype = "SunriseEffectReconstruct";

    /// <summary>
    /// World conversion map prototype used by the reconstruction enchantment.
    /// </summary>
    [DataField]
    public ProtoId<WorldConversionMapPrototype> ConversionMap = "ClockworkWorldConversion";

    /// <summary>
    /// Stimulant reagent injected into healed cultists during reconstruction.
    /// </summary>
    [DataField]
    public ProtoId<ReagentPrototype> EpinephrineReagent = "Epinephrine";

    /// <summary>
    /// Units of <see cref="EpinephrineReagent"/> injected into each healed cultist.
    /// </summary>
    [DataField]
    public FixedPoint2 EpinephrineAmount = FixedPoint2.New(5);

    /// <summary>
    /// Sound played when the shard is crushed in hand.
    /// </summary>
    [DataField]
    public SoundSpecifier ShatterSound = new SoundCollectionSpecifier("WindowShatter");

    /// <summary>
    /// Sound played when the reconstruction wave detonates.
    /// </summary>
    [DataField]
    public SoundSpecifier ReconstructSound = new SoundPathSpecifier("/Audio/_Sunrise/ClockworkCult/reconstruct.ogg");

    /// <summary>
    /// Sound played when a dead cultist is revived as a golem.
    /// </summary>
    [DataField]
    public SoundSpecifier ReviveSound = new SoundPathSpecifier("/Audio/_Sunrise/ClockworkCult/invoke_general.ogg");

    /// <summary>
    /// Radius of the heavy inner EMP pulse triggered by crushing an EMP-enchanted shard.
    /// </summary>
    [DataField]
    public float EmpRange = 4f;

    /// <summary>
    /// Energy drained by the shard's heavy inner EMP burst.
    /// </summary>
    [DataField]
    public float EmpEnergy = 10000f;

    /// <summary>
    /// Duration electronics remain disabled inside the heavy inner EMP radius.
    /// </summary>
    [DataField]
    public TimeSpan EmpDisableDuration = TimeSpan.FromSeconds(15);

    /// <summary>
    /// Radius of the light outer EMP pulse triggered by crushing an EMP-enchanted shard.
    /// </summary>
    [DataField]
    public float EmpLightRange = 6f;

    /// <summary>
    /// Energy drained by the shard's light outer EMP burst.
    /// </summary>
    [DataField]
    public float EmpLightEnergy = 3000f;

    /// <summary>
    /// Duration electronics remain disabled inside the light outer EMP radius.
    /// </summary>
    [DataField]
    public TimeSpan EmpLightDisableDuration = TimeSpan.FromSeconds(8);

    /// <summary>
    /// Radius of world conversion and healing during reconstruction.
    /// </summary>
    [DataField]
    public float ReconstructRadius = 4f;

    /// <summary>
    /// Brute damage healed on nearby living cultists during reconstruction.
    /// </summary>
    [DataField]
    public float ReconstructBruteHeal = 40f;

    /// <summary>
    /// Burn damage healed on nearby living cultists during reconstruction.
    /// </summary>
    [DataField]
    public float ReconstructBurnHeal = 40f;
}
