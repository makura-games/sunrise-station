using Content.Shared._Sunrise.Turrets;
using Content.Shared.Silicons.Laws;
using Content.Shared.Tag;
using Content.Shared.Chat.TypingIndicator;
using Robust.Shared.Audio;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;
using Robust.Shared.Utility;

namespace Content.Shared._Sunrise.ClockworkCult.Components;

[Serializable, NetSerializable]
public enum ClockworkBorgVisuals : byte
{
    GoldEyes,
}

/// <summary>
/// Общий пресет обращения шасси киборга в заводного слугу.
/// </summary>
[DataDefinition]
public sealed partial class ClockworkBorgPreset
{
    public static readonly EntProtoId DefaultNightVisionEffect = "SunriseClockworkBorgNightVision";

    /// <summary>Источник ночного зрения, назначаемый обращённому боргу.</summary>
    [DataField]
    public EntProtoId NightVisionEffect = DefaultNightVisionEffect;

    /// <summary>Пресет индикатора печати обращённого борга.</summary>
    [DataField]
    public ProtoId<TypingIndicatorPrototype> TypingIndicator = "SunriseClock";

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

    [DataField]
    public EntProtoId SoulVesselPrototype = "SunriseSoulVessel";

    public static ClockworkBorgPreset Default => new();
}

/// <summary>
/// Маркер обращённого заводного борга с настройками спрайта шасси на четыре направления.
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
/// Маркер ядра станционного ИИ, обращённого к Ратвару, с настройками слоя заводной рамки.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true)]
public sealed partial class ClockworkConvertedAiCoreComponent : Component
{
    /// <summary>Профиль турелей, действующий при наличии обращённого ИИ в ядре.</summary>
    [DataField]
    public ProtoId<TurretControlPrototype> TurretControl = "SunriseClockworkTurretControl";

    [DataField, AutoNetworkedField]
    public ResPath OverlayRsiPath = new("/Textures/_Sunrise/ClockworkCult/Mobs/clockwork_mobs.rsi");

    [DataField, AutoNetworkedField]
    public string OverlayState = "clockwork_frame";
}
