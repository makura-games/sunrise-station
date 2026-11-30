using Content.Shared.Silicons.Laws;
using Content.Shared.Tag;
using Robust.Shared.Audio;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Shared._Sunrise.ClockworkCult.Components;

[RegisterComponent]
public sealed partial class ClockworkBorgUpgradeComponent : Component
{
    /// <summary>
    /// Идентификатор набора законов борга после улучшения.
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
    public EntProtoId SoulVesselPrototype = "SunriseSoulVessel";

    public ClockworkBorgPreset ToPreset()
    {
        return new ClockworkBorgPreset
        {
            LawsetId = LawsetId,
            Modules = new List<EntProtoId>(Modules),
            ModuleTag = ModuleTag,
            SpriteRsiPath = SpriteRsiPath,
            BodyState = BodyState,
            MovementState = MovementState,
            UpgradeSound = UpgradeSound,
            WalkSpeedBonus = WalkSpeedBonus,
            SprintSpeedBonus = SprintSpeedBonus,
            MindRolePrototype = MindRolePrototype,
            SoulVesselPrototype = SoulVesselPrototype,
        };
    }
}
