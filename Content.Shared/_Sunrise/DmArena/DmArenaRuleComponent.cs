using Content.Shared.Inventory;
using Content.Shared.Roles;
using Robust.Shared.Map;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;

namespace Content.Shared._Sunrise.DmArena;

/// <summary>
/// Настройки и состояние ДМ арены.
/// </summary>
[RegisterComponent]
public sealed partial class DmArenaRuleComponent : Component
{
    [DataField]
    public ProtoId<StartingGearPrototype> Gear = "SunriseDmArenaBaseGear";

    [DataField]
    public List<DmArenaStoreItem> ShopItems = new();

    [DataField]
    public List<DmArenaStoreSet> Sets = new();

    [DataField]
    public int Budget = 100;

    [DataField]
    public TimeSpan CleanupInterval = TimeSpan.FromSeconds(25);

    [DataField]
    public float SweepDespawnTime = 10f;

    [DataField]
    public TimeSpan RespawnCooldown = TimeSpan.FromSeconds(5);

    [DataField]
    public TimeSpan CombatLock = TimeSpan.FromSeconds(10);

    [DataField]
    public float LightMultiplier = 1.15f;

    [DataField]
    public float HealingDelayMultiplier = 0.5f;

    /// <summary>
    /// В кого превращается игрок в режиме rofls.
    /// </summary>
    [DataField]
    public EntProtoId RoflsPrototype = "MobPig";

    [DataField]
    public SlotFlags LockedSlots =
        SlotFlags.OUTERCLOTHING | SlotFlags.HEAD | SlotFlags.BELT | SlotFlags.BACK | SlotFlags.SUITSTORAGE;

    [ViewVariables]
    public MapId? ArenaMap;

    [ViewVariables]
    public HashSet<EntityUid> ArenaGrids = new();

    [ViewVariables]
    public HashSet<EntityUid> Players = new();

    /// <summary>
    /// Нужна ли зачистка лута после боя.
    /// </summary>
    [ViewVariables]
    public bool NeedsSweep;

    [ViewVariables]
    public TimeSpan NextCleanup;

    public Dictionary<NetUserId, List<int>> Presets = new();

    public Dictionary<NetUserId, List<int>> LastLoadouts = new();

    public Dictionary<NetUserId, TimeSpan> RespawnCooldowns = new();
}
