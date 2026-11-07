using Content.Shared.Damage;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared._Sunrise.ClockworkCult.Arsenal.Components;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class ClockworkSpearComponent : Component
{
    [DataField, AutoNetworkedField]
    public EntityUid? LastThrower;
}

/// <summary>
/// Enchantment component for spears causing confusion on struck targets.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class ClockworkSpearConfuseEnchantComponent : Component
{
}

/// <summary>
/// Enchantment component for spears temporarily disabling struck targets.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class ClockworkSpearDisableEnchantComponent : Component
{
}

/// <summary>
/// Enchantment component for hammers dealing heavy crushing damage.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class ClockworkHammerCrushEnchantComponent : Component
{
}

/// <summary>
/// Enchantment component for hammers knocking held items from target hands.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class ClockworkHammerKnockoffEnchantComponent : Component
{
}

/// <summary>
/// Enchantment component for swords inflicting bleeding lacerations on strike.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class ClockworkSwordBloodshedEnchantComponent : Component
{
}

/// <summary>
/// Enchantment component for swords granting temporary attack speed flurry.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class ClockworkSwordSwordsmanEnchantComponent : Component
{
}

/// <summary>
/// Active attack speed buff component for sword flurry.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentPause]
public sealed partial class ClockworkSwordsmanBuffComponent : Component
{
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan EndTime;

    [DataField]
    public float OriginalAttackRate = 1.25f;
}

/// <summary>
/// Enchantment component for bucklers blinding attackers upon parry.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class ClockworkBucklerFlashEnchantComponent : Component
{
}

/// <summary>
/// Enchantment component for bucklers repelling attackers upon parry.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class ClockworkBucklerPushoffEnchantComponent : Component
{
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
[RegisterComponent, NetworkedComponent, AutoGenerateComponentPause]
public sealed partial class ClockworkRobeInvisBuffComponent : Component
{
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan EndTime;

    [DataField]
    public EntityUid Wearer;
}

/// <summary>
/// Active speed surge buff component for robe wearers.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentPause]
public sealed partial class ClockworkRobeSpeedBuffComponent : Component
{
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan EndTime;

    [DataField]
    public EntityUid Wearer;

    [DataField]
    public float SpeedModifier = 1.35f;
}

/// <summary>
/// Enchantment component for armor granting projectile and energy deflection.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class ClockworkArmorReflectEnchantComponent : Component
{
}

/// <summary>
/// Enchantment component for armor absorbing kinetic and blunt impacts.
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
/// Active hardening buff component providing high damage resistance.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentPause]
public sealed partial class ClockworkCuirassHardenBuffComponent : Component
{
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan EndTime;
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
[RegisterComponent, NetworkedComponent, AutoGenerateComponentPause]
public sealed partial class ClockworkGlovesFastpunchBuffComponent : Component
{
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan EndTime;

    [DataField]
    public float OriginalAttackRate = 1.5f;
}

/// <summary>
/// Active incendiary unarmed strike buff component.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentPause]
public sealed partial class ClockworkGlovesFireBuffComponent : Component
{
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan EndTime;
}

/// <summary>
/// Grants an action to invoke the slotted enchantment ability on an item.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class ClockworkEnchantActivatableComponent : Component
{
    [DataField, AutoNetworkedField]
    public EntProtoId Action = "ActionClockworkActivateEnchant";

    [DataField, AutoNetworkedField]
    public EntityUid? ActionEntity;
}

/// <summary>
/// Component for Judicial Visors allowing cultists to detect biological and technological threats.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class ClockworkJudicialVisorComponent : Component
{
    [DataField, AutoNetworkedField]
    public bool IsActive;

    [DataField, AutoNetworkedField]
    public EntProtoId ToggleAction = "ActionToggleJudicialVisor";

    [DataField, AutoNetworkedField]
    public EntityUid? ToggleActionEntity;
}
