using Content.Shared.Materials;
using Content.Shared.Stacks;
using Content.Shared.Whitelist;
using Robust.Shared.Audio;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared._Sunrise.FactionWorkshop;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, AutoGenerateComponentPause]
public sealed partial class FactionWorkshopComponent : Component
{
    /// <summary>
    /// Recipe category handled by this workshop.
    /// </summary>
    [DataField(required: true), AutoNetworkedField]
    public string Category = string.Empty;

    /// <summary>
    /// Faction associated with this workshop for power pool queries.
    /// </summary>
    [DataField, AutoNetworkedField]
    public ProtoId<SunriseFactionPrototype>? Faction;

    /// <summary>
    /// Optional whitelist restricting who can use this workshop.
    /// </summary>
    [DataField, AutoNetworkedField]
    public EntityWhitelist? Whitelist;

    /// <summary>
    /// Sound played when crafting finishes.
    /// </summary>
    [DataField]
    public SoundSpecifier? CraftSound;

    /// <summary>
    /// Optional fixed cooldown duration for this workshop between crafts.
    /// </summary>
    [DataField]
    public TimeSpan? CooldownDuration;

    /// <summary>
    /// Timestamp until which this workshop is busy.
    /// </summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoNetworkedField, AutoPausedField]
    public TimeSpan? BusyUntil;

    /// <summary>
    /// Cached available faction power for client prediction and UI display.
    /// </summary>
    [DataField, AutoNetworkedField]
    public int CachedAvailablePower;

    /// <summary>
    /// Sheet prototype spawned when dispensing materials (e.g. SheetBrass1).
    /// </summary>
    [DataField]
    public EntProtoId? DispenseSheetPrototype = "SheetBrass1";

    /// <summary>
    /// Material ID to dispense sheets of (e.g. Brass).
    /// </summary>
    [DataField]
    public ProtoId<MaterialPrototype>? DispenseMaterial = "Brass";

    /// <summary>
    /// Material amount per sheet (typically 100).
    /// </summary>
    [DataField]
    public int UnitsPerSheet = 100;

    /// <summary>
    /// Target material produced when converting stacks in this workshop.
    /// </summary>
    [DataField]
    public ProtoId<MaterialPrototype>? ConversionTargetMaterial;

    /// <summary>
    /// Stack-to-material conversion ratios (StackTypeId -> required stack count per 1 converted sheet).
    /// </summary>
    [DataField]
    public Dictionary<ProtoId<StackPrototype>, int> ConversionRatios = new();
}
