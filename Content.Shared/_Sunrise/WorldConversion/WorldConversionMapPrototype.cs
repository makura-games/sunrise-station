using Content.Shared.Maps;
using Content.Shared.Tag;
using Robust.Shared.Prototypes;

namespace Content.Shared._Sunrise.WorldConversion;

[Prototype]
public sealed partial class WorldConversionMapPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    /// <summary>
    /// Default floor tile to convert regular floor tiles into.
    /// </summary>
    [DataField]
    public ProtoId<ContentTileDefinition>? DefaultFloorTile;

    /// <summary>
    /// Floor tile mapping: Source tile -> Target tile.
    /// </summary>
    [DataField]
    public Dictionary<ProtoId<ContentTileDefinition>, ProtoId<ContentTileDefinition>> TileConversions = new();

    /// <summary>
    /// Wall mapping: Source wall entity -> Target wall entity.
    /// </summary>
    [DataField]
    public Dictionary<EntProtoId, EntProtoId> WallConversions = new();

    /// <summary>
    /// Direct entity mapping: Source entity prototype -> Target entity prototype.
    /// </summary>
    [DataField]
    public Dictionary<EntProtoId, EntProtoId> EntityConversions = new();

    /// <summary>
    /// Tag fallback mapping: Entity tag -> Target entity prototype.
    /// </summary>
    [DataField]
    public Dictionary<ProtoId<TagPrototype>, EntProtoId> TagConversions = new();

    /// <summary>
    /// Probability (0..1) that an eligible floor tile will be converted per pulse.
    /// </summary>
    [DataField]
    public float FloorConversionChance = 1f;

    /// <summary>
    /// Probability (0..1) that an eligible wall will be converted per pulse.
    /// </summary>
    [DataField]
    public float WallConversionChance = 1f;

    /// <summary>
    /// Optional per-prototype conversion probabilities overriding default entity conversion chance.
    /// </summary>
    [DataField]
    public Dictionary<EntProtoId, float> EntityConversionChances = new();
}
