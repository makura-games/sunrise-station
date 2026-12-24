using Content.Shared.Eui;
using Content.Shared.Roles;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._Sunrise.DmArena;

/// <summary>
/// Состояние окна магазина.
/// </summary>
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
    /// <summary>
    /// Доступные товары по номерам.
    /// </summary>
    public readonly Dictionary<int, DmArenaStoreItem> Items = items;

    /// <summary>
    /// Готовые наборы.
    /// </summary>
    public readonly List<DmArenaStoreSet> Sets = sets;

    /// <summary>
    /// Число бойцов.
    /// </summary>
    public readonly int PlayerCount = playerCount;

    /// <summary>
    /// Очки на покупку.
    /// </summary>
    public readonly int Budget = budget;

    /// <summary>
    /// Сохранённый набор.
    /// </summary>
    public readonly List<int>? Preset = preset;

    /// <summary>
    /// Набор прошлого захода.
    /// </summary>
    public readonly List<int>? Last = last;

    /// <summary>
    /// Базовое снаряжение бойца.
    /// </summary>
    public readonly ProtoId<StartingGearPrototype> BaseGear = baseGear;
}

[Serializable, NetSerializable]
public sealed class DmArenaKitMessage(List<int> items, bool save) : EuiMessageBase
{
    /// <summary>
    /// Номера выбранных товаров.
    /// </summary>
    public readonly List<int> Items = items;

    /// <summary>
    /// Сохранить вместо выхода на арену.
    /// </summary>
    public readonly bool Save = save;
}
