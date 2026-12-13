using Content.Shared.Eui;
using Content.Shared.Roles;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._Sunrise.DmArena;

[Serializable, NetSerializable]
public sealed class DmArenaKitEuiState(
    Dictionary<int, DmArenaStoreItem> items,
    List<DmArenaStoreSet> sets,
    int playerCount,
    int budget,
    List<int>? preset,
    List<int>? last,
    ProtoId<StartingGearPrototype> baseGear) : EuiStateBase
{
    public readonly Dictionary<int, DmArenaStoreItem> Items = items;
    public readonly List<DmArenaStoreSet> Sets = sets;
    public readonly int PlayerCount = playerCount;
    public readonly int Budget = budget;
    public readonly List<int>? Preset = preset;
    public readonly List<int>? Last = last;
    public readonly ProtoId<StartingGearPrototype> BaseGear = baseGear;
}

/// <summary>
/// Выход на арену с набором либо сохранение его в пресет.
/// </summary>
[Serializable, NetSerializable]
public sealed class DmArenaKitMessage(List<int> items, bool save) : EuiMessageBase
{
    public readonly List<int> Items = items;
    public readonly bool Save = save;
}
