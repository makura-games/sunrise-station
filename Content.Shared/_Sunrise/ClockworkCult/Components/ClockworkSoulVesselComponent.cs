using Content.Shared.Silicons.Laws;
using Content.Shared.Tag;
using Robust.Shared.Audio;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Shared._Sunrise.ClockworkCult.Components;

/// <summary>
/// Вместилище душ для захвата разума мёртвых и критических мобов или мозга, хранения души культиста и изгнания.
/// </summary>
[RegisterComponent]
public sealed partial class ClockworkSoulVesselComponent : Component
{
    /// <summary>
    /// Длительность захвата души мёртвого или критического моба в секундах.
    /// </summary>
    [DataField]
    public float CaptureBodyTime = 9f;

    /// <summary>
    /// Длительность захвата души мозга, позитронного мозга или MMI в секундах.
    /// </summary>
    [DataField]
    public float CaptureBrainTime = 4f;

    /// <summary>
    /// Длительность изгнания души Библией в секундах.
    /// </summary>
    [DataField]
    public float ExorcismTime = 4f;

    /// <summary>
    /// Прототип пепла после поглощения тела при захвате души.
    /// </summary>
    [DataField]
    public EntProtoId AshPrototype = "Ash";

    /// <summary>
    /// Прототип позитронного мозга после изгнания души.
    /// </summary>
    [DataField]
    public EntProtoId PositronicBrainPrototype = "PositronicBrain";

    /// <summary>
    /// Звук изгнания души Библией.
    /// </summary>
    [DataField]
    public SoundSpecifier? ExorcismSound = new SoundPathSpecifier("/Audio/_Sunrise/ClockworkCult/veryfar_noise.ogg");

    /// <summary>
    /// Длительность замешательства неправедника при попытке вставить вместилище души в борга.
    /// </summary>
    [DataField]
    public TimeSpan NonCultistConfusionDuration = TimeSpan.FromSeconds(20);

    /// <summary>
    /// Длительность дрожи неправедника при попытке вставить вместилище души в борга.
    /// </summary>
    [DataField]
    public TimeSpan NonCultistJitterDuration = TimeSpan.FromSeconds(12);

    /// <summary>
    /// Прототип штрафного замешательства неправедника.
    /// </summary>
    [DataField]
    public EntProtoId ConfusionStatusEffect = "StatusEffectSeeingRainbow";

    /// <summary>
    /// Набор законов заводного борга, собранного с вместилищем души.
    /// </summary>
    [DataField]
    public ProtoId<SiliconLawsetPrototype> BorgLawsetId = "RatvarLawset";

    /// <summary>
    /// Модули заводного борга, собранного с вместилищем души.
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
    /// Тег разрешённых модулей заводного борга, собранного с вместилищем души.
    /// </summary>
    [DataField]
    public ProtoId<TagPrototype> BorgModuleTag = "SunriseBorgModuleClockwork";

    /// <summary>
    /// Путь RSI заводного борга, собранного с вместилищем души.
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
            Modules = new List<EntProtoId>(BorgModules),
            ModuleTag = BorgModuleTag,
            SpriteRsiPath = BorgSpriteRsiPath,
            BodyState = BorgBodyState,
            MovementState = BorgMovementState,
            UpgradeSound = BorgConvertSound,
        };
    }
}
