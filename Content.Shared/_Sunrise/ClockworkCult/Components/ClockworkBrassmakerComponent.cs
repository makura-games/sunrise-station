using Content.Shared.Materials;
using Content.Shared.Tag;
using Robust.Shared.Audio;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared._Sunrise.ClockworkCult.Components;

/// <summary>
/// Brassmaking melter item that collects unanchored steel items and refines them into celestial brass sheets.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(fieldDeltas: true), AutoGenerateComponentPause]
public sealed partial class ClockworkBrassmakerComponent : Component
{
    /// <summary>
    /// Accumulated steel material units waiting to be refined into brass sheets.
    /// </summary>
    [DataField, AutoNetworkedField]
    public int StoredSteel;

    /// <summary>
    /// Steel material units required to produce one sheet of brass.
    /// </summary>
    [DataField, AutoNetworkedField]
    public int SteelPerBrass = 400;

    /// <summary>
    /// Maximum number of unmelted items that can be stored in the brassmaker at once.
    /// </summary>
    [DataField, AutoNetworkedField]
    public int MaxCollectedItems = 30;

    /// <summary>
    /// Maximum brass sheet stack size produced in one melt or topped up in hand.
    /// </summary>
    [DataField, AutoNetworkedField]
    public int MaxBrassStack = 30;

    /// <summary>
    /// Material prototype ID consumed during melting.
    /// </summary>
    [DataField]
    public ProtoId<MaterialPrototype> SteelMaterialId = "Steel";

    /// <summary>
    /// Tag prototype identifying brass sheets that should not be collected back into the melter.
    /// </summary>
    [DataField]
    public ProtoId<TagPrototype> BrassSheetTag = "SunriseClockworkBrassSheet";

    /// <summary>
    /// Container ID used to hold collected steel items before melting.
    /// </summary>
    [DataField]
    public string StorageContainerId = "brassmaker_storage";

    /// <summary>
    /// Brass sheet prototype spawned when refining steel.
    /// </summary>
    [DataField]
    public EntProtoId BrassPrototype = "SheetBrass1";

    /// <summary>
    /// Cooldown in seconds between melts.
    /// </summary>
    [DataField, AutoNetworkedField]
    public float Cooldown = 1f;

    /// <summary>
    /// Timestamp when the brassmaker can next melt collected items.
    /// </summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoNetworkedField, AutoPausedField]
    public TimeSpan NextUse;

    /// <summary>
    /// Sound played when melting steel into brass.
    /// </summary>
    [DataField]
    public SoundSpecifier? ProduceSound = new SoundPathSpecifier("/Audio/Machines/blender.ogg");
}
