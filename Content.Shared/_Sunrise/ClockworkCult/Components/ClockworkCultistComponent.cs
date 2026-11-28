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
    /// <summary>
    /// Серверный прогресс непрерывного воздействия святой воды и начало симптомов.
    /// </summary>
    public float HolyWaterExposureSeconds;
    public bool HolyWaterSymptoms;
    public TimeSpan? LastHolyWaterExposure;

    [DataField, AutoNetworkedField]
    public ProtoId<FactionIconPrototype> StatusIcon = "ClockworkCultFaction";

    /// <summary>
    /// NPC and friendly-fire faction ID assigned to Clockwork cultists.
    /// </summary>
    [DataField]
    public ProtoId<NpcFactionPrototype> ClockworkFactionId = "ClockworkCult";

    /// <summary>
    /// Station crew NPC faction ID removed on conversion and restored on deconversion.
    /// </summary>
    [DataField]
    public ProtoId<NpcFactionPrototype> NanoTrasenFactionId = "NanoTrasen";

    /// <summary>
    /// Collective mind channel ID for Hierophant's Network.
    /// </summary>
    [DataField]
    public ProtoId<CollectiveMindPrototype> CollectiveMindId = "ClockworkCult";

    /// <summary>
    /// Action entity for inspecting Ratvar's Veil.
    /// </summary>
    [DataField]
    public EntityUid? StudyVeilAction;

    /// <summary>
    /// Action entity for preparing Ratvar's magic.
    /// </summary>
    [DataField]
    public EntityUid? PrepareMagicAction;

    /// <summary>
    /// Action prototype for studying the veil.
    /// </summary>
    [DataField]
    public EntProtoId ActionStudyVeilPrototypeId = "ActionClockworkStudyVeil";

    /// <summary>
    /// Action prototype for preparing magic.
    /// </summary>
    [DataField]
    public EntProtoId ActionPrepareMagicPrototypeId = "ActionPrepareClockworkMagic";

    /// <summary>
    /// Mind role prototype ID for the cultist.
    /// </summary>
    [DataField]
    public EntProtoId MindRoleCultistPrototypeId = "MindRoleClockworkCultist";

    /// <summary>
    /// Greeting sound played upon conversion.
    /// </summary>
    [DataField]
    public SoundSpecifier GreetingSound = new SoundPathSpecifier("/Audio/_Sunrise/ClockworkCult/clockcult.ogg");
}
