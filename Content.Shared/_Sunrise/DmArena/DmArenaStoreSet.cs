using Content.Shared.Roles;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._Sunrise.DmArena;

/// <summary>
/// Готовый набор из товаров магазина арены.
/// </summary>
[DataDefinition, Serializable, NetSerializable]
public sealed partial class DmArenaStoreSet
{
    [DataField(required: true)]
    public LocId Name;

    [DataField(required: true)]
    public List<ProtoId<StartingGearPrototype>> Items = new();
}
