using Content.Shared.StatusIcon;
using Robust.Shared.Audio;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared._Sunrise.ClockworkCult.Components;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class ClockworkCultistComponent : Component
{
    [DataField, AutoNetworkedField]
    public ProtoId<FactionIconPrototype> StatusIcon = "ClockworkCultFaction";

    [DataField, AutoNetworkedField]
    public bool HandsGlowing = false;

    [DataField, AutoNetworkedField]
    public bool HasHalo = false;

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
