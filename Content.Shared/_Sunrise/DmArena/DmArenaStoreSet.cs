using Content.Shared.Roles;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._Sunrise.DmArena;

/// <summary>
/// Готовый набор товаров.
/// </summary>
[DataDefinition, Serializable, NetSerializable]
public sealed partial class DmArenaStoreSet
{
    /// <summary>
    /// Название набора.
    /// </summary>
    [DataField(required: true)]
    public LocId Name;

    /// <summary>
    /// Снаряжения товаров набора.
    /// </summary>
    [DataField(required: true)]
    public List<ProtoId<StartingGearPrototype>> Items = new();
}
