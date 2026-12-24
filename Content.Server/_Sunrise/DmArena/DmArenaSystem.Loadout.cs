using System.Linq;
using Content.Server.Preferences.Managers;
using Content.Server.Station.Systems;
using Content.Shared._Sunrise.DmArena;
using Content.Shared.Dataset;
using Content.Shared.Inventory;
using Content.Shared.Medical.Healing;
using Content.Shared.Mind;
using Content.Shared.Preferences;
using Content.Shared.Roles;
using Content.Shared.Stacks;
using Robust.Shared.Enums;
using Robust.Shared.Map;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Server._Sunrise.DmArena;

public sealed partial class DmArenaSystem
{
    // Эта часть: окно выбора, проверка покупки и выдача тела

    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private IServerPreferencesManager _prefs = default!;
    [Dependency] private StationSpawningSystem _stationSpawning = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private MetaDataSystem _meta = default!;

    private static readonly ProtoId<LocalizedDatasetPrototype> NamePrefixDataset = "NamesOperationPrefix";

    private readonly List<EntityCoordinates> _spawnPoints = new();

    [SubscribeNetworkEvent]
    private void OnJoinRequest(DmArenaJoinRequestEvent ev, EntitySessionEventArgs args)
    {
        TryOpenLoadout(args.SenderSession);
    }

    /// <summary>
    /// Открывает магазин призраку, если это разрешено.
    /// </summary>
    public bool TryOpenLoadout(ICommonSession session)
    {
        if (IsPreloadDue)
            EnsureRule();

        if (!CanOpenLoadout(session))
            return false;

        if (_activeEuis.Remove(session, out var previous))
            previous.Close();

        var eui = new DmArenaKitEui(this, _ruleEntity!.Value);
        _eui.OpenEui(eui, session);
        _activeEuis[session] = eui;
        return true;
    }

    /// <summary>
    /// Арена открыта, игрок свободный призрак и не на задержке.
    /// </summary>
    public bool CanOpenLoadout(ICommonSession session, bool quiet = false)
    {
        if (!IsOpen)
        {
            if (!quiet)
                SendStatus(session);

            return false;
        }

        if (CurrentRule is not { ArenaMap: not null } rule
            || session.AttachedEntity is not { } ghost
            || !IsIdleGhost(ghost))
            return false;

        if (DebugNoCooldown.Contains(session.UserId)
            || !rule.RespawnCooldowns.TryGetValue(session.UserId, out var until)
            || until <= _timing.CurTime)
            return true;

        if (!quiet)
        {
            var seconds = (int) Math.Ceiling((until - _timing.CurTime).TotalSeconds);
            _popup.PopupEntity(Loc.GetString("dm-arena-respawn-cooldown", ("seconds", seconds)), ghost, ghost);
        }

        return false;
    }

    /// <summary>
    /// Забывает закрытое окно.
    /// </summary>
    public void OnEuiClosed(ICommonSession session, DmArenaKitEui eui)
    {
        if (_activeEuis.TryGetValue(session, out var current) && current == eui)
            _activeEuis.Remove(session);
    }

    private void CloseEuis()
    {
        // Close меняет словарь, поэтому копия
        foreach (var (session, eui) in _activeEuis.ToList())
        {
            if (session.Status != SessionStatus.Disconnected)
                eui.Close();
        }

        _activeEuis.Clear();
    }

    /// <summary>
    /// Обновляет открытые окна.
    /// </summary>
    public void RefreshLoadouts()
    {
        foreach (var eui in _activeEuis.Values)
        {
            eui.StateDirty();
        }
    }

    /// <summary>
    /// Товары, наборы и сохранённый выбор игрока.
    /// </summary>
    public DmArenaKitEuiState GetLoadoutState(EntityUid ruleEntity, NetUserId userId)
    {
        var rule = Comp<DmArenaRuleComponent>(ruleEntity);
        var shop = GetShop(rule);
        var sets = rule.Sets
            .Where(set => set.Items.All(gear => shop.Values.Any(item => item.Gear == gear)))
            .ToList();

        return new DmArenaKitEuiState(
            shop,
            sets,
            rule.Players.Count,
            rule.Budget,
            Usable(shop, rule.Presets.GetValueOrDefault(userId)),
            Usable(shop, rule.LastLoadouts.GetValueOrDefault(userId)),
            rule.Gear);
    }

    /// <summary>
    /// Есть ли такое снаряжение в магазине.
    /// </summary>
    public bool IsShopItem(ProtoId<StartingGearPrototype> gear)
    {
        return _proto.Index(RulePrototype)
                   .TryGetComponent<DmArenaRuleComponent>(out var rule, EntityManager.ComponentFactory)
               && rule.ShopItems.Any(item => item.Gear == gear);
    }

    /// <summary>
    /// Сохраняет набор, если его можно купить.
    /// </summary>
    public void SavePreset(EntityUid ruleEntity, NetUserId userId, List<int> items)
    {
        if (TryComp<DmArenaRuleComponent>(ruleEntity, out var rule)
            && DmArenaShop.IsValid(GetShop(rule), items, rule.Budget, _proto))
            rule.Presets[userId] = new List<int>(items);
    }

    /// <summary>
    /// Создаёт бойца с набором и переносит в него игрока. false, если вход невозможен.
    /// </summary>
    public bool TrySpawnPlayer(ICommonSession session, EntityUid ruleEntity, List<int> items)
    {
        if (!CanOpenLoadout(session, true)
            || session.AttachedEntity is not { } ghost
            || !TryComp<DmArenaRuleComponent>(ruleEntity, out var rule)
            || !DmArenaShop.IsValid(GetShop(rule), items, rule.Budget, _proto)
            || GetRandomSpawnPoint(rule) is not { } coords
            || !_mind.TryGetMind(ghost, out _, out var mind))
            return false;

        var originalBody = mind.OwnedEntity != ghost ? mind.OwnedEntity : null;
        var ownerId = mind.UserId;

        if (CreateFighter(session, rule, mind, coords, items) is not { } mob)
            return false;

        EnsureComp<DmArenaFighterComponent>(mob).RuleEntity = ruleEntity;

        if (!_mindSwap.TrySwapTempMind(session, mob))
        {
            QueueDel(mob);
            return false;
        }

        // Метка только после успешной подмены, иначе останется на теле без бойца
        if (originalBody is { } body && ownerId is { } userId)
            EnsureComp<DmArenaDormantBodyComponent>(body).UserId = userId;

        rule.Players.Add(mob);
        rule.NeedsSweep = true;
        rule.LastLoadouts[session.UserId] = new List<int>(items);
        _activeEuis.Remove(session);
        BroadcastStatus();
        return true;
    }

    private EntityUid? CreateFighter(
        ICommonSession session,
        DmArenaRuleComponent rule,
        MindComponent mind,
        EntityCoordinates coords,
        List<int> items)
    {
        var profile = BuildArenaProfile(mind);

        if (DebugRofls.Contains(session.UserId))
        {
            var pig = Spawn(rule.RoflsPrototype, coords);
            _mind.MakeSentient(pig);

            if (profile != null)
                _meta.SetEntityName(pig, profile.Name);

            return pig;
        }

        var mob = _stationSpawning.SpawnPlayerMob(coords, null, profile, null);
        EquipLoadout(mob, rule, items);
        return mob;
    }

    private HumanoidCharacterProfile? BuildArenaProfile(MindComponent mind)
    {
        if (mind.UserId is not { } userId
            || !_prefs.TryGetCachedPreferences(userId, out var prefs)
            || prefs.SelectedCharacter is not HumanoidCharacterProfile selected)
            return null;

        var prefix = Loc.GetString(_random.Pick(_proto.Index(NamePrefixDataset).Values));
        return selected.WithName(Loc.GetString("dm-arena-fighter-name", ("prefix", prefix), ("name", selected.Name)));
    }

    private void EquipLoadout(EntityUid mob, DmArenaRuleComponent rule, List<int> items)
    {
        _stationSpawning.EquipStartingGear(mob, rule.Gear);

        foreach (var item in items.Select(index => rule.ShopItems[index]).OrderByDescending(item => item.EquipFirst))
        {
            var kept = ClearReplacedSlots(mob, item.Gear);
            _stationSpawning.EquipStartingGear(mob, item.Gear);
            RestoreDependentSlots(mob, kept);
        }

        ScaleHealingDelay(mob, rule.HealingDelayMultiplier);
    }

    private void ScaleHealingDelay(EntityUid uid, float multiplier)
    {
        if (TryComp<HealingComponent>(uid, out var healing))
        {
            healing.Delay *= multiplier;
            Dirty(uid, healing);
            EnsureComp<DmArenaHealingComponent>(uid);
        }

        var children = Transform(uid).ChildEnumerator;
        while (children.MoveNext(out var child))
        {
            ScaleHealingDelay(child, multiplier);
        }
    }

    // Отделённая часть стопки создаётся из прототипа и теряет ускорение
    [SubscribeLocalEvent]
    private void OnHealingSplit(Entity<DmArenaHealingComponent> ent, ref StackSplitEvent args)
    {
        if (!TryComp<HealingComponent>(ent, out var source) || !TryComp<HealingComponent>(args.NewId, out var split))
            return;

        split.Delay = source.Delay;
        Dirty(args.NewId, split);
        EnsureComp<DmArenaHealingComponent>(args.NewId);
    }

    private List<(string Slot, EntityUid Item)> ClearReplacedSlots(EntityUid mob, ProtoId<StartingGearPrototype> gear)
    {
        var kept = new List<(string Slot, EntityUid Item)>();
        if (!_inventory.TryGetSlots(mob, out var definitions))
            return kept;

        foreach (var slot in _proto.Index(gear).Equipment.Keys)
        {
            if (!_inventory.TryGetSlotEntity(mob, slot, out var old))
                continue;

            // Карманы снимаются вместе с одеждой: сохраняем их содержимое
            foreach (var dependent in definitions.Where(x => x.DependsOn == slot))
            {
                if (_inventory.TryGetSlotEntity(mob, dependent.Name, out var content)
                    && _inventory.TryUnequip(mob, dependent.Name, silent: true, force: true))
                    kept.Add((dependent.Name, content.Value));
            }

            _inventory.TryUnequip(mob, slot, silent: true, force: true);
            QueueDel(old);
        }

        return kept;
    }

    private void RestoreDependentSlots(EntityUid mob, List<(string Slot, EntityUid Item)> kept)
    {
        foreach (var (slot, item) in kept)
        {
            if (!_inventory.TryEquip(mob, item, slot, silent: true, force: true))
                QueueDel(item);
        }
    }

    private Dictionary<int, DmArenaStoreItem> GetShop(DmArenaRuleComponent rule)
    {
        return rule.ShopItems
            .Index()
            .Where(x => !DebugDisabledItems.Contains(x.Item.Gear.Id))
            .ToDictionary(x => x.Index, x => x.Item);
    }

    private static List<int>? Usable(Dictionary<int, DmArenaStoreItem> shop, List<int>? indexes)
    {
        return indexes?.All(shop.ContainsKey) == true ? indexes : null;
    }

    private EntityCoordinates? GetRandomSpawnPoint(DmArenaRuleComponent rule)
    {
        _spawnPoints.Clear();

        var query = EntityQueryEnumerator<DmArenaSpawnPointComponent, TransformComponent>();
        while (query.MoveNext(out _, out _, out var xform))
        {
            if (xform.GridUid is { } grid && rule.ArenaGrids.Contains(grid))
                _spawnPoints.Add(xform.Coordinates);
        }

        return _spawnPoints.Count > 0 ? _random.Pick(_spawnPoints) : null;
    }
}
