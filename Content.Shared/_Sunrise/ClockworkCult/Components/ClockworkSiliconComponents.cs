using Content.Shared.Silicons.Laws;
using Content.Shared.Tag;
using Robust.Shared.Audio;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Shared._Sunrise.ClockworkCult.Components;

/// <summary>
/// Shared configuration preset for converting a cyborg chassis into a Clockwork Servant.
/// </summary>
[DataDefinition]
public sealed partial class ClockworkBorgPreset
{
    [DataField]
    public ProtoId<SiliconLawsetPrototype> LawsetId = "RatvarLawset";

    [DataField]
    public List<EntProtoId> Modules = new()
    {
        "SunriseBorgModuleClockworkCombat",
        "SunriseBorgModuleClockworkTools",
        "SunriseBorgModuleClockworkBrass",
        "SunriseBorgModuleClockworkGripper",
    };

    [DataField]
    public ProtoId<TagPrototype> ModuleTag = "SunriseBorgModuleClockwork";

    [DataField]
    public ResPath SpriteRsiPath = new("/Textures/_Sunrise/ClockworkCult/Mobs/clockwork_mobs.rsi");

    [DataField]
    public string BodyState = "cyborg";

    [DataField]
    public string MovementState = "cyborg_moving";

    [DataField]
    public SoundSpecifier UpgradeSound = new SoundPathSpecifier("/Audio/_Sunrise/ClockworkCult/reconstruct.ogg");

    [DataField]
    public float WalkSpeedBonus;

    [DataField]
    public float SprintSpeedBonus;

    [DataField]
    public EntProtoId MindRolePrototype = "MindRoleClockworkCultist";

    public static readonly ClockworkBorgPreset Default = new();
}

/// <summary>
/// Marks a cyborg chassis converted into a full Clockwork Servant and drives its 4-directional chassis sprite.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true)]
public sealed partial class ClockworkBorgComponent : Component
{
    [DataField, AutoNetworkedField]
    public ResPath SpriteRsiPath = new("/Textures/_Sunrise/ClockworkCult/Mobs/clockwork_mobs.rsi");

    [DataField, AutoNetworkedField]
    public string BodyState = "cyborg";

    [DataField, AutoNetworkedField]
    public string MovementState = "cyborg_moving";
}

/// <summary>
/// Marks a station AI core whose held AI has been converted to Ratvar and renders the clockwork frame overlay.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true)]
public sealed partial class ClockworkConvertedAiCoreComponent : Component
{
    [DataField, AutoNetworkedField]
    public ResPath OverlayRsiPath = new("/Textures/_Sunrise/ClockworkCult/Mobs/clockwork_mobs.rsi");

    [DataField, AutoNetworkedField]
    public string OverlayState = "clockwork_frame";
}
