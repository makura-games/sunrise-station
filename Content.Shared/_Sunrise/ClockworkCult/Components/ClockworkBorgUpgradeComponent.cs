using Content.Shared._Sunrise.CollectiveMind;
using Content.Shared.NPC.Prototypes;
using Content.Shared.Silicons.Laws;
using Content.Shared.Tag;
using Robust.Shared.Audio;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Shared._Sunrise.ClockworkCult.Components;

[RegisterComponent, NetworkedComponent]
public sealed partial class ClockworkBorgUpgradeComponent : Component
{
    /// <summary>
    /// Identifier of the borg lawset installed upon upgrade.
    /// </summary>
    [DataField]
    public ProtoId<SiliconLawsetPrototype> LawsetId = "RatvarLawset";

    [DataField]
    public SoundSpecifier UpgradeSound = new SoundPathSpecifier("/Audio/_Sunrise/ClockworkCult/reconstruct.ogg");

    [DataField]
    public float WalkSpeedBonus = 0f;

    [DataField]
    public float SprintSpeedBonus = 0f;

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
    public EntProtoId MindRolePrototype = "MindRoleClockworkCultist";

    [DataField]
    public ProtoId<NpcFactionPrototype> ClockworkFactionId = "ClockworkCult";

    [DataField]
    public ProtoId<NpcFactionPrototype> NanoTrasenFactionId = "NanoTrasen";

    [DataField]
    public ProtoId<CollectiveMindPrototype> CollectiveMindId = "ClockworkCult";

    public ClockworkBorgPreset ToPreset()
    {
        return new ClockworkBorgPreset
        {
            LawsetId = LawsetId,
            Modules = Modules,
            ModuleTag = ModuleTag,
            SpriteRsiPath = SpriteRsiPath,
            BodyState = BodyState,
            MovementState = MovementState,
            UpgradeSound = UpgradeSound,
            WalkSpeedBonus = WalkSpeedBonus,
            SprintSpeedBonus = SprintSpeedBonus,
            MindRolePrototype = MindRolePrototype,
        };
    }
}
