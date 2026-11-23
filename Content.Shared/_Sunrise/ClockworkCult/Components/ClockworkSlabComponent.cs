using Content.Shared._Sunrise.ItemEnchant;
using Content.Shared.Item;
using Robust.Shared.Audio;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared._Sunrise.ClockworkCult.Components;

/// <summary>
/// Marks a clockwork slab capable of invoking and channeling Ratvarian slab enchantments.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class ClockworkSlabComponent : Component
{
    /// <summary>
    /// Enchantment ID for the stun invocation.
    /// </summary>
    [DataField]
    public ProtoId<ItemEnchantPrototype> StunEnchant = "ClockworkEnchantSlabStun";

    /// <summary>
    /// Enchantment ID for the knock invocation.
    /// </summary>
    [DataField]
    public ProtoId<ItemEnchantPrototype> KnockEnchant = "ClockworkEnchantSlabKnock";

    /// <summary>
    /// Enchantment ID for the wall terraforming invocation.
    /// </summary>
    [DataField]
    public ProtoId<ItemEnchantPrototype> ReformEnchant = "ClockworkEnchantSlabReform";

    /// <summary>
    /// Enchantment ID for the teleportation invocation.
    /// </summary>
    [DataField]
    public ProtoId<ItemEnchantPrototype> TeleportEnchant = "ClockworkEnchantSlabTeleport";

    /// <summary>
    /// Enchantment ID for the wound mending invocation.
    /// </summary>
    [DataField]
    public ProtoId<ItemEnchantPrototype> HealEnchant = "ClockworkEnchantSlabHeal";

    /// <summary>
    /// Enchantment ID for the structure and self disguise invocation.
    /// </summary>
    [DataField]
    public ProtoId<ItemEnchantPrototype> HideEnchant = "ClockworkEnchantSlabHide";

    /// <summary>
    /// Status effect prototype applied to mute non-cultist targets on stun.
    /// </summary>
    [DataField]
    public EntProtoId MutedStatusEffect = "StatusEffectMuted";

    /// <summary>
    /// Status effect prototype applied to make stunned targets stutter.
    /// </summary>
    [DataField]
    public EntProtoId StutterStatusEffect = "StatusEffectStutter";

    /// <summary>
    /// Status effect prototype forcing stunned targets to speak Ratvarian temporarily.
    /// </summary>
    [DataField]
    public EntProtoId RatvarianStatusEffect = "StatusEffectRatvarianLanguage";

    /// <summary>
    /// Visual effect entity spawned at teleport destinations.
    /// </summary>
    [DataField]
    public EntProtoId SparkEffectPrototype = "EffectSparks";

    /// <summary>
    /// Disguised false solid wall prototype created by the reform invocation.
    /// </summary>
    [DataField]
    public EntProtoId FalseWallPrototype = "SunriseWallSolidFalse";

    /// <summary>
    /// Optional additional wall prototype IDs allowed for terraforming besides walls with WallReplacementMarker.
    /// </summary>
    [DataField]
    public HashSet<EntProtoId> ReformableWallPrototypes = new();

    /// <summary>
    /// Sound played when a slab teleport completes.
    /// </summary>
    [DataField]
    public SoundSpecifier TeleportSound = new SoundPathSpecifier("/Audio/Machines/phasein.ogg");

    /// <summary>
    /// Sound played when unbolting doors, unlocking storages, or uncuffing targets.
    /// </summary>
    [DataField]
    public SoundSpecifier KnockSound = new SoundPathSpecifier("/Audio/Magic/knock.ogg");

    /// <summary>
    /// Sound played when invoking slab effects such as stun, heal, reform, or disguise.
    /// </summary>
    [DataField]
    public SoundSpecifier ReformSound = new SoundPathSpecifier("/Audio/_Sunrise/ClockworkCult/cult_spell.ogg");

    /// <summary>
    /// Sound played when a non-cultist activates a self-disguised slab plushie.
    /// </summary>
    [DataField]
    public SoundSpecifier PlushieSound = new SoundCollectionSpecifier("ToySqueak");

    /// <summary>
    /// Channeling duration required to complete a blink or altar teleport.
    /// </summary>
    [DataField]
    public TimeSpan TeleportDoAfterDelay = TimeSpan.FromSeconds(1.5);

    /// <summary>
    /// Minimum distance required for a short blink teleport.
    /// </summary>
    [DataField]
    public float BlinkMinRange = 1.0f;

    /// <summary>
    /// Maximum distance allowed for a short blink teleport.
    /// </summary>
    [DataField]
    public float BlinkMaxRange = 7.0f;

    /// <summary>
    /// Knockdown duration applied by the stun invocation.
    /// </summary>
    [DataField]
    public TimeSpan StunKnockdownDuration = TimeSpan.FromSeconds(3);

    /// <summary>
    /// Stamina damage dealt by the stun invocation.
    /// </summary>
    [DataField]
    public float StunStaminaDamage = 55f;

    /// <summary>
    /// Flash duration applied by the stun invocation.
    /// </summary>
    [DataField]
    public TimeSpan StunFlashDuration = TimeSpan.FromSeconds(2);

    /// <summary>
    /// Mute status effect duration applied by the stun invocation.
    /// </summary>
    [DataField]
    public TimeSpan StunMuteDuration = TimeSpan.FromSeconds(10);

    /// <summary>
    /// Stutter status effect duration applied by the stun invocation.
    /// </summary>
    [DataField]
    public TimeSpan StunStutterDuration = TimeSpan.FromSeconds(16);

    /// <summary>
    /// Ratvarian speech duration applied by the stun invocation.
    /// </summary>
    [DataField]
    public TimeSpan StunRatvarianDuration = TimeSpan.FromSeconds(20);

    /// <summary>
    /// Visual jitter duration applied by the stun invocation.
    /// </summary>
    [DataField]
    public TimeSpan StunJitterDuration = TimeSpan.FromSeconds(16);

    /// <summary>
    /// EMP pulse radius triggered when stunning a cyborg chassis.
    /// </summary>
    [DataField]
    public float StunBorgEmpRange = 2f;

    /// <summary>
    /// EMP energy drain triggered when stunning a cyborg chassis.
    /// </summary>
    [DataField]
    public float StunBorgEmpEnergy = 10000f;

    /// <summary>
    /// EMP disable duration triggered when stunning a cyborg chassis.
    /// </summary>
    [DataField]
    public TimeSpan StunBorgEmpDuration = TimeSpan.FromSeconds(15);

    /// <summary>
    /// Brute damage healed on humanoid cultists by the heal invocation.
    /// </summary>
    [DataField]
    public float HumanoidBruteHeal = 30f;

    /// <summary>
    /// Burn damage healed on humanoid cultists by the heal invocation.
    /// </summary>
    [DataField]
    public float HumanoidBurnHeal = 30f;

    /// <summary>
    /// Total damage healed on non-humanoid clockwork constructs by the heal invocation.
    /// </summary>
    [DataField]
    public float ConstructHeal = 50f;

    /// <summary>
    /// Original item size saved before self-disguising as a plushie.
    /// </summary>
    [ViewVariables]
    public ProtoId<ItemSizePrototype>? OriginalItemSize;

    /// <summary>
    /// Component types dynamically copied from the disguise plushie prototype and removed on reveal.
    /// </summary>
    [ViewVariables]
    public List<Type> DisguiseAddedComponents = new();

    /// <summary>
    /// Original emit-sound settings saved for components that already exist on the slab before self-disguising.
    /// </summary>
    [ViewVariables]
    public Dictionary<Type, (SoundSpecifier? Sound, bool Positional)> DisguiseSavedEmitSounds = new();
}
