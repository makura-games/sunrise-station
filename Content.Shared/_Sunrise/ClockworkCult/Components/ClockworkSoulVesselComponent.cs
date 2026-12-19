using Content.Shared.Silicons.Laws;
using Content.Shared.Tag;
using Robust.Shared.Audio;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Shared._Sunrise.ClockworkCult.Components;

/// <summary>
/// Параметры наказания чужака при установке сосуда и настройки обращения борга.
/// </summary>
[RegisterComponent]
public sealed partial class ClockworkSoulVesselComponent : Component
{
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

}
