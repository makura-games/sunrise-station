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
    // Настройки и состояние арены; логика в DmArenaSystem

    /// <summary>
    /// Базовое снаряжение бойца.
    /// </summary>
    [DataField]
    public ProtoId<StartingGearPrototype> Gear = "SunriseDmArenaBaseGear";

    /// <summary>
    /// Товары магазина.
    /// </summary>
    [DataField]
    public List<DmArenaStoreItem> ShopItems = new();

    /// <summary>
    /// Готовые наборы.
    /// </summary>
    [DataField]
    public List<DmArenaStoreSet> Sets = new();

    /// <summary>
    /// Очки на одну покупку.
    /// </summary>
    [DataField]
    public int Budget = 100;

    /// <summary>
    /// Период уборки, в секундах.
    /// </summary>
    [DataField]
    public TimeSpan CleanupInterval = TimeSpan.FromSeconds(25);

    /// <summary>
    /// Через сколько секунд исчезает брошенный предмет.
    /// </summary>
    [DataField]
    public float SweepDespawnTime = 10f;

    /// <summary>
    /// Задержка повторного входа, в секундах.
    /// </summary>
    [DataField]
    public TimeSpan RespawnCooldown = TimeSpan.FromSeconds(5);

    /// <summary>
    /// Сколько секунд после урона нельзя выйти.
    /// </summary>
    [DataField]
    public TimeSpan CombatLock = TimeSpan.FromSeconds(10);

    /// <summary>
    /// Множитель яркости ламп карты.
    /// </summary>
    [DataField]
    public float LightMultiplier = 1.15f;

    /// <summary>
    /// Множитель времени лечения: меньше 1 ускоряет.
    /// </summary>
    [DataField]
    public float HealingDelayMultiplier = 0.5f;

    /// <summary>
    /// Животное для режима rofls.
    /// </summary>
    [DataField]
    public EntProtoId RoflsPrototype = "MobPig";

    /// <summary>
    /// Слоты, которые нельзя снять с другого бойца.
    /// </summary>
    [DataField]
    public SlotFlags LockedSlots =
        SlotFlags.OUTERCLOTHING | SlotFlags.HEAD | SlotFlags.BELT | SlotFlags.BACK | SlotFlags.SUITSTORAGE;

    /// <summary>
    /// Загруженная карта.
    /// </summary>
    [ViewVariables]
    public MapId? ArenaMap;

    /// <summary>
    /// Гриды арены.
    /// </summary>
    [ViewVariables]
    public HashSet<EntityUid> ArenaGrids = new();

    /// <summary>
    /// Живые бойцы.
    /// </summary>
    [ViewVariables]
    public HashSet<EntityUid> Players = new();

    /// <summary>
    /// Нужна уборка после боя.
    /// </summary>
    [ViewVariables]
    public bool NeedsSweep;

    /// <summary>
    /// Время следующей уборки.
    /// </summary>
    [ViewVariables]
    public TimeSpan NextCleanup;

    /// <summary>
    /// Сохранённые наборы игроков.
    /// </summary>
    public Dictionary<NetUserId, List<int>> Presets = new();

    /// <summary>
    /// Наборы прошлого захода.
    /// </summary>
    public Dictionary<NetUserId, List<int>> LastLoadouts = new();

    /// <summary>
    /// Когда игрокам снова можно войти.
    /// </summary>
    public Dictionary<NetUserId, TimeSpan> RespawnCooldowns = new();
}
