using Content.Shared._Sunrise.FactionWorkshop;
using Content.Shared.Chemistry.Reagent;
using Content.Shared._Sunrise.CollectiveMind;
using Content.Shared.NPC.Prototypes;
using Content.Shared.StatusIcon;
using Robust.Shared.Audio;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared._Sunrise.ClockworkCult.Components;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class ClockworkCultistComponent : Component
{
    /// <summary>Серверное правило, к которому привязаны личные цели этого культиста.</summary>
    [ViewVariables]
    public EntityUid? ObjectiveRule;

    public static readonly ProtoId<SunriseFactionPrototype> DefaultWorkshopFaction = "Clockwork";
    public static readonly ProtoId<NpcFactionPrototype> DefaultClockworkFactionId = "ClockworkCult";

    /// <summary>Прототип подготовленной ауры Мидаса.</summary>
    [DataField, AutoNetworkedField]
    public EntProtoId MidasSpellPrototype = "SunriseTouchSpellMidas";

    /// <summary>Действие подготовленного касания Мидаса.</summary>
    [DataField, AutoNetworkedField]
    public EntProtoId MidasActionPrototype = "ActionClockworkMidasTouch";

    /// <summary>Фракция, оплачивающая подготовку Мидаса.</summary>
    [DataField, AutoNetworkedField]
    public ProtoId<SunriseFactionPrototype> MidasFaction = DefaultWorkshopFaction;

    /// <summary>Звук подготовки и резервный звук касания.</summary>
    [DataField, AutoNetworkedField]
    public SoundSpecifier MidasCastSound = new SoundPathSpecifier("/Audio/_Sunrise/ClockworkCult/invoke_general.ogg");

    /// <summary>Базовая задержка подготовки касания.</summary>
    [DataField, AutoNetworkedField]
    public TimeSpan MidasCastDelay = TimeSpan.FromSeconds(3);

    /// <summary>Реагент, удаляемый при обращении.</summary>
    [DataField]
    public ProtoId<ReagentPrototype> HolyWaterReagent = "Holywater";

    /// <summary>Перерыв, сбрасывающий накопление святой воды.</summary>
    [DataField]
    public TimeSpan ExposureResetDelay = TimeSpan.FromSeconds(3);

    /// <summary>
    /// Серверный прогресс непрерывного воздействия святой воды и начало симптомов.
    /// </summary>
    public float HolyWaterExposureSeconds;
    public bool HolyWaterSymptoms;
    public TimeSpan? LastHolyWaterExposure;

    [DataField, AutoNetworkedField]
    public ProtoId<FactionIconPrototype> StatusIcon = "ClockworkCultFaction";

    /// <summary>
    /// Фракция NPC и защиты от дружественного огня заводных культистов.
    /// </summary>
    [DataField]
    public ProtoId<NpcFactionPrototype> ClockworkFactionId = DefaultClockworkFactionId;

    /// <summary>
    /// Фракция экипажа, удаляемая при обращении и восстанавливаемая при деконвертации.
    /// </summary>
    [DataField]
    public ProtoId<NpcFactionPrototype> NanoTrasenFactionId = "NanoTrasen";

    /// <summary>
    /// Канал коллективного разума сети Иерофанта.
    /// </summary>
    [DataField]
    public ProtoId<CollectiveMindPrototype> CollectiveMindId = "ClockworkCult";

    /// <summary>
    /// Сущность действия изучения Завесы Ратвара.
    /// </summary>
    [DataField]
    public EntityUid? StudyVeilAction;

    /// <summary>
    /// Сущность действия подготовки магии Ратвара.
    /// </summary>
    [DataField]
    public EntityUid? PrepareMagicAction;

    /// <summary>
    /// Прототип действия изучения Завесы.
    /// </summary>
    [DataField]
    public EntProtoId ActionStudyVeilPrototypeId = "ActionClockworkStudyVeil";

    /// <summary>
    /// Прототип действия подготовки магии.
    /// </summary>
    [DataField]
    public EntProtoId ActionPrepareMagicPrototypeId = "ActionPrepareClockworkMagic";

    /// <summary>
    /// Прототип роли разума культиста.
    /// </summary>
    [DataField]
    public EntProtoId MindRoleCultistPrototypeId = "MindRoleClockworkCultist";

    /// <summary>
    /// Приветственный звук при обращении.
    /// </summary>
    [DataField]
    public SoundSpecifier GreetingSound = new SoundPathSpecifier("/Audio/_Sunrise/ClockworkCult/clockcult.ogg");
}
