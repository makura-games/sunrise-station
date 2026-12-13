using Content.Shared.Roles;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._Sunrise.DmArena;

/// <summary>
/// Товар магазина арены. Название и описание берутся из прототипа <see cref="Sprite"/>.
/// </summary>
[DataDefinition, Serializable, NetSerializable]
public sealed partial class DmArenaStoreItem
{
    [DataField(required: true)]
    public ProtoId<StartingGearPrototype> Gear;

    [DataField(required: true)]
    public LocId Category;

    [DataField]
    public LocId? Group;

    [DataField(required: true)]
    public EntProtoId Sprite;

    [DataField(required: true)]
    public int Cost;

    [DataField]
    public bool EquipFirst;

    [DataField]
    public bool InHand;

    [DataField]
    public int MaxCount = 1;

    [DataField]
    public string? AmmoType;

    // "base" доступно всегда
    [DataField]
    public string? AmmoFor;
}
