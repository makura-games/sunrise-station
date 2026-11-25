using Content.Shared.Silicons.Laws;
using Content.Shared.Tag;
using Robust.Shared.Audio;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Shared._Sunrise.ClockworkCult.Components;

/// <summary>
/// Soul vessel item capable of capturing dead/critical minds or brains, hosting a cultist soul, and being exorcised.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class ClockworkSoulVesselComponent : Component
{
    /// <summary>
    /// Duration in seconds to capture a soul from a dead or critical mob.
    /// </summary>
    [DataField, AutoNetworkedField]
    public float CaptureBodyTime = 9f;

    /// <summary>
    /// Duration in seconds to capture a soul from a brain, positronic brain, or MMI.
    /// </summary>
    [DataField, AutoNetworkedField]
    public float CaptureBrainTime = 4f;

    /// <summary>
    /// Duration in seconds to exorcise a soul vessel using a Bible.
    /// </summary>
    [DataField, AutoNetworkedField]
    public float ExorcismTime = 4f;

    /// <summary>
    /// Ash prototype spawned when a mob's body is consumed during soul capture.
    /// </summary>
    [DataField]
    public EntProtoId AshPrototype = "Ash";

    /// <summary>
    /// Positronic brain prototype spawned when a soul vessel is exorcised.
    /// </summary>
    [DataField]
    public EntProtoId PositronicBrainPrototype = "PositronicBrain";

    /// <summary>
    /// Sound played when a soul vessel is exorcised with a Bible.
    /// </summary>
    [DataField]
    public SoundSpecifier? ExorcismSound = new SoundPathSpecifier("/Audio/_Sunrise/ClockworkCult/veryfar_noise.ogg");

    /// <summary>
    /// Confusion duration applied when a non-cultist attempts to insert a soul vessel into a borg chassis.
    /// </summary>
    [DataField]
    public TimeSpan NonCultistConfusionDuration = TimeSpan.FromSeconds(20);

    /// <summary>
    /// Jitter duration applied when a non-cultist attempts to insert a soul vessel into a borg chassis.
    /// </summary>
    [DataField]
    public TimeSpan NonCultistJitterDuration = TimeSpan.FromSeconds(12);

    /// <summary>
    /// Status effect prototype for non-cultist confusion penalty.
    /// </summary>
    [DataField]
    public EntProtoId ConfusionStatusEffect = "StatusEffectSeeingRainbow";

    /// <summary>
    /// Lawset installed when assembling a clocked borg with a soul vessel.
    /// </summary>
    [DataField]
    public ProtoId<SiliconLawsetPrototype> BorgLawsetId = "RatvarLawset";

    /// <summary>
    /// Modules installed when assembling a clocked borg with a soul vessel.
    /// </summary>
    [DataField]
    public List<EntProtoId> BorgModules = new()
    {
        "SunriseBorgModuleClockworkCombat",
        "SunriseBorgModuleClockworkTools",
        "SunriseBorgModuleClockworkBrass",
        "SunriseBorgModuleClockworkGripper",
    };

    /// <summary>
    /// Whitelist tag assigned to a clocked borg assembled with a soul vessel.
    /// </summary>
    [DataField]
    public ProtoId<TagPrototype> BorgModuleTag = "SunriseBorgModuleClockwork";

    /// <summary>
    /// Sprite RSI path for a clocked borg assembled with a soul vessel.
    /// </summary>
    [DataField]
    public ResPath BorgSpriteRsiPath = new("/Textures/_Sunrise/ClockworkCult/Mobs/clockwork_mobs.rsi");

    [DataField]
    public string BorgBodyState = "cyborg";

    [DataField]
    public string BorgMovementState = "cyborg_moving";

    [DataField]
    public SoundSpecifier BorgConvertSound = new SoundPathSpecifier("/Audio/_Sunrise/ClockworkCult/reconstruct.ogg");

    public ClockworkBorgPreset ToBorgPreset()
    {
        return new ClockworkBorgPreset
        {
            LawsetId = BorgLawsetId,
            Modules = BorgModules,
            ModuleTag = BorgModuleTag,
            SpriteRsiPath = BorgSpriteRsiPath,
            BodyState = BorgBodyState,
            MovementState = BorgMovementState,
            UpgradeSound = BorgConvertSound,
        };
    }
}
