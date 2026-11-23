using Content.Shared.Damage;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared._Sunrise.ClockworkCult.Arsenal.Components;

/// <summary>
/// Marker and tracking component for the Ratvarian spear.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class ClockworkSpearComponent : Component
{
    /// <summary>
    /// Last cultist who threw the spear.
    /// </summary>
    [DataField, AutoNetworkedField]
    public EntityUid? LastThrower;
}

/// <summary>
/// Marks thrown Ratvarian arsenal weapons so fellow cultists catch them safely out of the air.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class ClockworkThrownWeaponComponent : Component
{
    /// <summary>
    /// Whether temporarily suppressed throw embed flags must be restored after collision processing.
    /// </summary>
    public bool RestorePending;

    /// <summary>
    /// Simulation tick after which suppressed throw flags should be restored.
    /// </summary>
    public uint RestoreAfterTick;

    /// <summary>
    /// Whether <c>EmbeddableProjectileComponent.EmbedOnThrow</c> should be restored to true.
    /// </summary>
    public bool RestoreEmbedOnThrow;
}

/// <summary>
/// Marker component for Ratvarian swords supporting UseInHand enchantment menu selection.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class ClockworkSwordComponent : Component
{
}

/// <summary>
/// Tracks brief light flash state emitted by enchanted brass bucklers.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, AutoGenerateComponentPause]
public sealed partial class ClockworkBucklerComponent : Component
{
    /// <summary>
    /// Timestamp when the buckler's flash point light turns off.
    /// </summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoNetworkedField, AutoPausedField]
    public TimeSpan LightOffTime;

    /// <summary>
    /// Whether the temporary flash point light is currently enabled.
    /// </summary>
    [DataField, AutoNetworkedField]
    public bool LightFlashActive;
}

/// <summary>
/// Hides revealed cultist glowing arms when worn in the outerClothing slot.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class ClockworkHideGlowingArmsComponent : Component
{
}

/// <summary>
/// Applies blunt impact damage and knockdown if a knocked-back target hits a static hard obstacle.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, AutoGenerateComponentPause]
public sealed partial class ClockworkKnockbackImpactComponent : Component
{
    /// <summary>
    /// Attacker that initiated the knockback throw.
    /// </summary>
    [DataField, AutoNetworkedField]
    public EntityUid? Origin;

    /// <summary>
    /// Blunt damage inflicted when colliding with a static solid wall or structure.
    /// </summary>
    [DataField, AutoNetworkedField]
    public float BluntDamage = 10f;

    /// <summary>
    /// Knockdown duration applied upon wall collision.
    /// </summary>
    [DataField, AutoNetworkedField]
    public TimeSpan KnockdownDuration = TimeSpan.FromSeconds(2);

    /// <summary>
    /// Timeout timestamp after which this temporary tracker is removed even without landing events.
    /// </summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoNetworkedField, AutoPausedField]
    public TimeSpan ExpireTime;
}

/// <summary>
/// Enchantment component for spears causing confusion on struck targets.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class ClockworkSpearConfuseEnchantComponent : Component
{
    /// <summary>
    /// Status effect prototype applied for target disorientation.
    /// </summary>
    [DataField, AutoNetworkedField]
    public EntProtoId RainbowStatusEffect = "StatusEffectSeeingRainbow";
}

/// <summary>
/// Enchantment component for spears triggering an electrical touch EMP and stamina shock.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class ClockworkSpearDisableEnchantComponent : Component
{
}

/// <summary>
/// Enchantment component for hammers dealing heavy crushing damage and point EMP.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class ClockworkHammerCrushEnchantComponent : Component
{
}

/// <summary>
/// Enchantment component for hammers throwing targets violently backwards.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class ClockworkHammerKnockoffEnchantComponent : Component
{
}

/// <summary>
/// Enchantment component for swords inflicting bleeding lacerations and blood loss on strike.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class ClockworkSwordBloodshedEnchantComponent : Component
{
}

/// <summary>
/// Enchantment component for swords granting a temporary attack speed flurry.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class ClockworkSwordSwordsmanEnchantComponent : Component
{
}

/// <summary>
/// Active attack speed buff component for sword flurry.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, AutoGenerateComponentPause]
public sealed partial class ClockworkSwordsmanBuffComponent : Component
{
    /// <summary>
    /// Timestamp when the swordsman flurry expires.
    /// </summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoNetworkedField, AutoPausedField]
    public TimeSpan EndTime;

    /// <summary>
    /// Base attack rate preserved for restoration when the buff ends.
    /// </summary>
    [DataField, AutoNetworkedField]
    public float OriginalAttackRate = 1.25f;

    /// <summary>
    /// Temporary slash damage inflicted per strike while swordsman is active.
    /// </summary>
    [DataField, AutoNetworkedField]
    public float BuffedDamage = 15f;

    /// <summary>
    /// Cultist currently wielding the buffed sword.
    /// </summary>
    [DataField, AutoNetworkedField]
    public EntityUid? Holder;
}

/// <summary>
/// Enchantment component for bucklers emitting a blinding light flash.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class ClockworkBucklerFlashEnchantComponent : Component
{
    /// <summary>
    /// Status effect prototype applied for secondary disorientation after flash.
    /// </summary>
    [DataField, AutoNetworkedField]
    public EntProtoId RainbowStatusEffect = "StatusEffectSeeingRainbow";
}

/// <summary>
/// Enchantment component for bucklers knocking down and shoving attackers away.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class ClockworkBucklerPushoffEnchantComponent : Component
{
    /// <summary>
    /// Status effect prototype applied when shoving targets back.
    /// </summary>
    [DataField, AutoNetworkedField]
    public EntProtoId RainbowStatusEffect = "StatusEffectSeeingRainbow";
}

/// <summary>
/// Enchantment component for robes granting brief cloaking upon activation.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class ClockworkRobeInvisEnchantComponent : Component
{
}

/// <summary>
/// Enchantment component for robes granting brief speed surges upon activation.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class ClockworkRobeSpeedEnchantComponent : Component
{
}

/// <summary>
/// Active cloaking buff component for robe wearers.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, AutoGenerateComponentPause]
public sealed partial class ClockworkRobeInvisBuffComponent : Component
{
    /// <summary>
    /// Timestamp when the robe camouflage expires.
    /// </summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoNetworkedField, AutoPausedField]
    public TimeSpan EndTime;

    /// <summary>
    /// Wearer currently cloaked by the robe.
    /// </summary>
    [DataField, AutoNetworkedField]
    public EntityUid? Wearer;

    /// <summary>
    /// Whether <c>StealthComponent</c> was added by this robe activation and should be removed on shutdown.
    /// </summary>
    [DataField, AutoNetworkedField]
    public bool AddedStealth;
}

/// <summary>
/// Active speed surge buff component for robe wearers.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, AutoGenerateComponentPause]
public sealed partial class ClockworkRobeSpeedBuffComponent : Component
{
    /// <summary>
    /// Timestamp when the speed surge expires.
    /// </summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoNetworkedField, AutoPausedField]
    public TimeSpan EndTime;

    /// <summary>
    /// Wearer currently receiving the movement speed surge.
    /// </summary>
    [DataField, AutoNetworkedField]
    public EntityUid? Wearer;

    /// <summary>
    /// Movement speed multiplier granted while active.
    /// </summary>
    [DataField, AutoNetworkedField]
    public float SpeedModifier = 1.35f;
}

/// <summary>
/// Enchantment component for armor granting energy beam deflection.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class ClockworkArmorReflectEnchantComponent : Component
{
}

/// <summary>
/// Enchantment component for armor absorbing one external attack.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class ClockworkArmorAbsorbEnchantComponent : Component
{
}

/// <summary>
/// Enchantment component for armor granting temporary hardened resistance.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class ClockworkArmorHardenEnchantComponent : Component
{
}

/// <summary>
/// Active hardening buff component providing temporarily strengthened armor modifiers.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, AutoGenerateComponentPause]
public sealed partial class ClockworkCuirassHardenBuffComponent : Component
{
    /// <summary>
    /// Timestamp when the hardened plates relax.
    /// </summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoNetworkedField, AutoPausedField]
    public TimeSpan EndTime;

    /// <summary>
    /// Wearer activating the hardened plates.
    /// </summary>
    [DataField, AutoNetworkedField]
    public EntityUid? Wearer;

    /// <summary>
    /// Runtime backup of the armor's original modifier set restored on buff shutdown.
    /// </summary>
    public DamageModifierSet? OriginalModifiers;
}

/// <summary>
/// Enchantment component for gloves granting increased unarmed strike rate.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class ClockworkGlovesFastpunchEnchantComponent : Component
{
}

/// <summary>
/// Enchantment component for gloves granting stunning unarmed strikes.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class ClockworkGlovesStunhandEnchantComponent : Component
{
}

/// <summary>
/// Enchantment component for gloves igniting targets on unarmed strike.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class ClockworkGlovesFireEnchantComponent : Component
{
}

/// <summary>
/// Active unarmed strike speed buff component.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, AutoGenerateComponentPause]
public sealed partial class ClockworkGlovesFastpunchBuffComponent : Component
{
    /// <summary>
    /// Timestamp when the fast punch buff expires.
    /// </summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoNetworkedField, AutoPausedField]
    public TimeSpan EndTime;

    /// <summary>
    /// Wearer whose unarmed attack speed is multiplied.
    /// </summary>
    [DataField, AutoNetworkedField]
    public EntityUid? Wearer;

    /// <summary>
    /// Unarmed attack rate multiplier while active.
    /// </summary>
    [DataField, AutoNetworkedField]
    public float AttackRateMultiplier = 3f;
}

/// <summary>
/// Active incendiary unarmed strike buff component.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, AutoGenerateComponentPause]
public sealed partial class ClockworkGlovesFireBuffComponent : Component
{
    /// <summary>
    /// Timestamp when the red flame buff expires.
    /// </summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoNetworkedField, AutoPausedField]
    public TimeSpan EndTime;

    /// <summary>
    /// Wearer whose unarmed attacks ignite non-cultists.
    /// </summary>
    [DataField, AutoNetworkedField]
    public EntityUid? Wearer;

    /// <summary>
    /// Fire stacks applied per unarmed strike.
    /// </summary>
    [DataField, AutoNetworkedField]
    public float FireStacks = 1.5f;
}

/// <summary>
/// Grants an action to invoke the slotted enchantment ability on an item.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class ClockworkEnchantActivatableComponent : Component
{
    /// <summary>
    /// Action prototype granted to activate the slotted enchantment.
    /// </summary>
    [DataField, AutoNetworkedField]
    public EntProtoId Action = "ActionClockworkActivateEnchant";

    /// <summary>
    /// Spawned action entity for this item.
    /// </summary>
    [DataField, AutoNetworkedField]
    public EntityUid? ActionEntity;
}

/// <summary>
/// Component for Judicial Visors allowing cultists to switch between flash immunity and night vision.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class ClockworkJudicialVisorComponent : Component
{
    /// <summary>
    /// Whether the visor's night vision mode is currently active.
    /// </summary>
    [DataField, AutoNetworkedField]
    public bool IsActive;

    /// <summary>
    /// Action prototype for toggling the judicial visor mode.
    /// </summary>
    [DataField, AutoNetworkedField]
    public EntProtoId ToggleAction = "ActionToggleJudicialVisor";

    /// <summary>
    /// Spawned toggle action entity.
    /// </summary>
    [DataField, AutoNetworkedField]
    public EntityUid? ToggleActionEntity;
}
