using System.Diagnostics.CodeAnalysis;
using System.Linq;
using Content.Shared._Sunrise.SponsorInventory;
using Content.Shared._Sunrise.SunriseCCVars;
using Content.Sunrise.Interfaces.Shared;
using Robust.Client.Player;
using Robust.Shared.Configuration;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Client._Sunrise.SponsorInventory;

/// <summary>
/// Клиентский кеш спонсорского инвентаря для лобби и сетевой мост к серверу.
/// </summary>
public sealed partial class SunriseInventorySystem : SharedSunriseInventorySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IPrototypeManager _prototype = default!;
    [Dependency] private IGameTiming _timing = default!;

    private readonly Dictionary<int, SunriseInventoryProfile> _profiles = new();
    private SponsorInventoryCatalog _catalog = SponsorInventoryCatalog.Empty;
    private SponsorInventoryOwnership _ownership = new(SponsorInventoryCatalog.Empty, []);
    private SponsorInventoryItemInfo[] _receivedItems = [];
    private int _sponsorTier;
    private int? _balance;
    private bool _hasInventoryData;
    private bool _inventoryUnavailable;
    private bool _purchaseInFlight;

    // Попытка покупки живёт в системе, а не в окне: ответ сервера может прийти, когда окно уже закрыто.
    private PurchaseAttempt? _purchaseAttempt;
    private SponsorInventoryPurchaseResult? _unseenPurchaseResult;
    private TimeSpan? _nextExpiryRealTime;
    private DateTime _serverUtcAtSync = DateTime.UtcNow;
    private TimeSpan _realTimeAtSync;
    private ISharedSponsorsManager? _sponsors;
    private IClientSponsorInventoryManager? _manager;

    public event Action? InventoryDataChanged;

    public event Action<SponsorInventoryPurchaseResult>? InventoryPurchaseResultReceived;

    /// <summary>
    /// Каталог с индексами поиска; пересобирается только при смене версии каталога.
    /// </summary>
    public SponsorInventoryCatalog Catalog => _catalog;

    /// <summary>
    /// Снимок владения локального игрока. Сроки записей сверяются с синхронизированным временем сервера.
    /// </summary>
    public SponsorInventoryOwnership Ownership => _ownership;

    /// <summary>
    /// Предметы каталога, как их прислал сервер: включая те, для которых в этой сборке нет прототипа.
    /// </summary>
    public IReadOnlyList<SponsorInventoryItemInfo> ReceivedItems => _receivedItems;

    public bool HasInventoryData => _hasInventoryData;

    /// <summary>
    /// Сервер ответил, что данных инвентаря нет: сайт недоступен или инвентарь выключен.
    /// </summary>
    public bool InventoryUnavailable => _inventoryUnavailable;

    public bool PurchaseInFlight => _purchaseInFlight;

    /// <summary>
    /// Наигранное и требуемое время для записей, закрытых требованием наигранного времени; null, если числа неизвестны.
    /// </summary>
    public SponsorPlaytimeProgress? PlaytimeProgress => _manager?.PlaytimeProgress;

    public override void Initialize()
    {
        base.Initialize();

        IoCManager.Instance!.TryResolveType(out _sponsors);
        IoCManager.Instance!.TryResolveType(out _manager);
    }

    public override void Shutdown()
    {
        base.Shutdown();

        _profiles.Clear();
        ResetInventoryData();
        _inventoryUnavailable = false;
        _purchaseInFlight = false;
        _purchaseAttempt = null;
        _unseenPurchaseResult = null;
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);

        if (_nextExpiryRealTime is not { } nextExpiry || _timing.RealTime < nextExpiry)
            return;

        // Сервер о наступлении срока не сообщает: раскладки и интерфейс обновляются по часам клиента.
        RevalidateProfiles();
        PushLocalInventory();
        ScheduleNextExpiry();
        InventoryDataChanged?.Invoke();
    }

    [SubscribeNetworkEvent]
    private void OnInitialData(SunriseInventoryInitialDataEvent ev)
    {
        SyncServerClock(ev.ServerUtcNow);
        _profiles.Clear();

        if (ev.Data is not { } data)
        {
            ResetInventoryData();
            _inventoryUnavailable = true;
            InventoryDataChanged?.Invoke();
            return;
        }

        _catalog = SunriseInventoryCatalogFactory.GetOrCreateCatalog(_catalog, data, _prototype, Log);
        _ownership = new SponsorInventoryOwnership(_catalog, data.Entries, GetServerUtcNow);
        _receivedItems = data.Items;
        _sponsorTier = data.SponsorTier;
        _balance = data.Balance;
        _hasInventoryData = true;
        _inventoryUnavailable = false;

        foreach (var (slot, profile) in ev.Profiles)
        {
            _profiles[slot] = profile.Clone();
        }

        PushLocalInventory();
        ScheduleNextExpiry();
        InventoryDataChanged?.Invoke();
    }

    [SubscribeNetworkEvent]
    private void OnEntriesChanged(SunriseInventoryEntriesChangedEvent ev)
    {
        if (!_hasInventoryData)
            return;

        SyncServerClock(ev.ServerUtcNow);
        _ownership = new SponsorInventoryOwnership(_catalog, ev.Entries, GetServerUtcNow);
        _sponsorTier = ev.SponsorTier;
        _balance = ev.Balance;

        RevalidateProfiles();
        PushLocalInventory();
        ScheduleNextExpiry();
        InventoryDataChanged?.Invoke();
    }

    [SubscribeNetworkEvent]
    private void OnProfileSynced(SunriseInventoryProfileSyncedEvent ev)
    {
        ApplyInventoryProfile(ev.Slot, ev.Profile);
        InventoryDataChanged?.Invoke();
    }

    [SubscribeNetworkEvent]
    private void OnPurchaseResult(SunriseInventoryPurchaseResultEvent ev)
    {
        var result = ev.Result;
        var changed = false;
        _purchaseInFlight = false;

        if (result.Balance is { } balance && balance != _balance)
        {
            _balance = balance;
            changed = true;
        }

        if (result.Success && _hasInventoryData)
        {
            // Покупка приносит только новые записи: каталог и раскладки остаются прежними.
            _ownership = _ownership.WithEntries(result.Entries);
            PushLocalInventory();
            ScheduleNextExpiry();
            changed = true;
        }

        // Определённый ответ завершает попытку: следующей нужен новый ключ, иначе сайт вернёт прежний ответ.
        if (result.Success || !SunriseInventoryPurchaseErrors.KeepsIdempotencyKey(result.Error))
            _purchaseAttempt = null;

        // Без открытого окна результат ждёт его следующего открытия.
        if (InventoryPurchaseResultReceived is { } handler)
            handler(result);
        else
            _unseenPurchaseResult = result;

        if (changed)
            InventoryDataChanged?.Invoke();
    }

    /// <summary>
    /// Копия раскладки слота персонажа; пустая, если раскладки нет.
    /// </summary>
    public SunriseInventoryProfile GetInventoryProfile(int slot)
    {
        return _profiles.TryGetValue(slot, out var profile)
            ? profile.Clone()
            : new SunriseInventoryProfile();
    }

    /// <summary>
    /// Раскладка очищается от недоступных предметов, сохраняется и отправляется на сервер.
    /// </summary>
    public void SetInventoryProfile(int slot, SunriseInventoryProfile profile)
    {
        if (_player.LocalSession == null || !_hasInventoryData)
            return;

        var validProfile = SunriseInventoryValidation.EnsureValid(profile, _prototype, _ownership);

        ApplyInventoryProfile(slot, validProfile);
        InventoryDataChanged?.Invoke();
        RaiseNetworkEvent(new SunriseInventoryProfileChangedEvent(slot, validProfile));
    }

    /// <summary>
    /// Надевает на куклу предпросмотра вещи из раскладки слота персонажа для указанной должности.
    /// </summary>
    public void ApplyInventoryToPreview(EntityUid dummy, int slot, string? jobId)
    {
        if (!_hasInventoryData || !_profiles.TryGetValue(slot, out var profile))
            return;

        var validProfile = SunriseInventoryValidation.EnsureValid(profile, _prototype, _ownership);
        var selection = SunriseInventoryValidation.GetEffectiveSelection(validProfile, jobId);
        var usedItems = new HashSet<string>();
        foreach (var (slotName, itemId) in selection.SlotItems)
        {
            if (!usedItems.Add(itemId) || !_catalog.TryGetItem(itemId, out var item))
                continue;

            var spawned = Spawn(item.Prototype, MapCoordinates.Nullspace);
            if (!TryReplaceSlotItem(dummy, slotName, spawned, force: true) && Exists(spawned))
                Del(spawned);
        }
    }

    public void RequestInitialData()
    {
        if (_player.LocalSession == null)
            return;

        RaiseNetworkEvent(new SunriseInventoryInitialDataRequestEvent());
    }

    public int GetSponsorTier()
    {
        if (_hasInventoryData)
            return _sponsorTier;

        // До прихода данных инвентаря тир берётся из привилегий спонсора, если клиентский менеджер его знает.
        return _player.LocalSession is { } session
            ? _sponsors?.GetSponsorTier(session.UserId) ?? 0
            : 0;
    }

    public int? GetBalance()
    {
        return _balance;
    }

    /// <summary>
    /// Текущее время сервера в UTC, восстановленное по последней синхронизации.
    /// </summary>
    public DateTime GetServerUtcNow()
    {
        return _serverUtcAtSync + (_timing.RealTime - _realTimeAtSync);
    }

    public bool CanUseItem(string itemId, string? jobId)
    {
        return SunriseInventoryValidation.CanUseItem(itemId, jobId, _prototype, _ownership);
    }

    /// <summary>
    /// Создаёт ключ идемпотентности для одной попытки покупки.
    /// Ключ берётся при открытии подтверждения и передаётся в каждую повторную отправку этой попытки.
    /// </summary>
    public static string CreatePurchaseKey()
    {
        return Guid.NewGuid().ToString();
    }

    /// <summary>
    /// Возвращает ключ идемпотентности попытки покупки позиции. Вызывается при открытии подтверждения:
    /// попытка этой же позиции, не получившая определённого ответа, продолжается с прежним ключом.
    /// </summary>
    public string GetPurchaseKey(string? itemId, string? packId)
    {
        if (_purchaseAttempt is { } attempt && attempt.ItemId == itemId && attempt.PackId == packId)
            return attempt.Key;

        var key = CreatePurchaseKey();
        _purchaseAttempt = new PurchaseAttempt(itemId, packId, key, false);
        return key;
    }

    /// <summary>
    /// Есть ли отправленная покупка этой позиции, на которую ещё нет определённого ответа.
    /// </summary>
    public bool HasUnresolvedPurchase(string? itemId, string? packId)
    {
        return _purchaseAttempt is { Sent: true } attempt && attempt.ItemId == itemId && attempt.PackId == packId;
    }

    /// <summary>
    /// Отменяет попытку покупки, если её запрос ещё не уходил на сервер.
    /// </summary>
    public void CancelPurchaseAttempt()
    {
        if (_purchaseAttempt is { Sent: false })
            _purchaseAttempt = null;
    }

    /// <summary>
    /// Отдаёт результат покупки, пришедший, пока его никто не слушал. Повторный вызов вернёт false.
    /// </summary>
    public bool TryTakeUnseenPurchaseResult([NotNullWhen(true)] out SponsorInventoryPurchaseResult? result)
    {
        result = _unseenPurchaseResult;
        _unseenPurchaseResult = null;
        return result != null;
    }

    public void PurchaseInventoryItem(string? itemId, string? packId, string idempotencyKey)
    {
        if (!_cfg.GetCVar(SunriseCCVars.SponsorWindowEnabled) || _player.LocalSession == null)
            return;

        _purchaseInFlight = true;
        _purchaseAttempt = new PurchaseAttempt(itemId, packId, idempotencyKey, true);
        _unseenPurchaseResult = null;
        RaiseNetworkEvent(new SunriseInventoryPurchaseRequestEvent(itemId, packId, idempotencyKey));
    }

    /// <summary>
    /// Сохраняет выбор питомца в CVar и дублирует его в кеш сервера.
    /// </summary>
    public void SelectPet(string? petSelection)
    {
        _cfg.SetCVar(SunriseCCVars.SponsorPet, petSelection ?? string.Empty);
        RaiseNetworkEvent(new SunriseInventoryPetSelectedEvent(petSelection));
    }

    private void ApplyInventoryProfile(int slot, SunriseInventoryProfile profile)
    {
        if (profile.IsEmpty())
            _profiles.Remove(slot);
        else
            _profiles[slot] = profile.Clone();
    }

    private void ResetInventoryData()
    {
        _catalog = SponsorInventoryCatalog.Empty;
        _ownership = new SponsorInventoryOwnership(_catalog, [], GetServerUtcNow);
        _receivedItems = [];
        _sponsorTier = 0;
        _balance = null;
        _hasInventoryData = false;
        _nextExpiryRealTime = null;
        _manager?.SetLocalInventory(_catalog, null);
    }

    // Сервер пересылает раскладки при смене записей, только когда предмет из них снова стал доступен:
    // предметы без действующей записи убираются на месте.
    private void RevalidateProfiles()
    {
        foreach (var slot in _profiles.Keys.ToArray())
        {
            ApplyInventoryProfile(slot, SunriseInventoryValidation.EnsureValid(_profiles[slot], _prototype, _ownership));
        }
    }

    // Запоминает момент ближайшего истечения срока, чтобы не опрашивать записи каждый кадр.
    private void ScheduleNextExpiry()
    {
        _nextExpiryRealTime = null;
        if (!_hasInventoryData)
            return;

        DateTime? nearest = null;
        foreach (var entry in _ownership.Entries)
        {
            if (entry.ExpiresAt is not { } expiresAt || !_ownership.IsEntryActive(entry))
                continue;

            if (nearest == null || expiresAt < nearest)
                nearest = expiresAt;
        }

        if (nearest is { } value)
            _nextExpiryRealTime = _realTimeAtSync + (value - _serverUtcAtSync);
    }

    private void PushLocalInventory()
    {
        _manager?.SetLocalInventory(_catalog, _ownership);
    }

    private void SyncServerClock(DateTime serverUtcNow)
    {
        _serverUtcAtSync = serverUtcNow;
        _realTimeAtSync = _timing.RealTime;
    }

    private sealed record PurchaseAttempt(string? ItemId, string? PackId, string Key, bool Sent);
}
