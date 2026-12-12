using System.Threading;
using System.Threading.Tasks;
using Content.Server._Sunrise.SponsorLoadout;
using Content.Shared._Sunrise.SponsorInventory;
using Content.Shared.GameTicking;
using Content.Shared.Players.RateLimiting;
using Content.Sunrise.Interfaces.Shared;
using Robust.Shared.Enums;
using Robust.Shared.Network;
using Robust.Shared.Player;

namespace Content.Server._Sunrise.SponsorInventory;

// Асинхронная часть обработчиков уходит в RunGuarded, а продолжения возвращаются в главный поток: общие словари меняются только в нём.
public sealed partial class SunriseInventorySystem
{
    private void OnPlayerStatusChanged(object? sender, SessionStatusEventArgs args)
    {
        if (args.NewStatus != SessionStatus.Disconnected)
            return;

        var userId = args.Session.UserId;
        _profiles.Remove(userId);
        _sentCatalogVersions.Remove(userId);
        _sentOwnerships.Remove(userId);
        _normalizedProfiles.Remove(userId);
        _nextInitialDataRequests.Remove(userId);
    }

    /// <summary>
    /// Забывает раскладку удалённого персонажа, чтобы она не перешла к новому персонажу в том же слоте.
    /// Строку в базе данных удаляет сама транзакция удаления персонажа.
    /// </summary>
    public void OnCharacterDeleted(NetUserId userId, int slot)
    {
        if (!_profiles.TryGetValue(userId, out var stored) || !stored.Remove(slot))
            return;

        _normalizedProfiles.Remove(userId);
        if (_player.TryGetSessionById(userId, out var session))
            RunGuarded(SendInitialDataAsync(session, refresh: false), "character deleted", userId);
    }

    [SubscribeLocalEvent(after: [typeof(SponsorLoadoutSystem)])]
    private void OnPlayerSpawnComplete(PlayerSpawnCompleteEvent ev)
    {
        if (_manager == null)
            return;

        RemoveUnavailableLoadoutItems(ev.Mob, ev.Profile, ev.JobId, ev.Player);

        // Если раскладки игрока уже в кэше, задача завершается синхронно, внутри этого обработчика.
        RunGuarded(ApplySelectedInventoryAsync(ev.Mob, ev.JobId, ev.Player), "apply on spawn", ev.Player.UserId);
    }

    [SubscribeNetworkEvent]
    private void OnInitialDataRequest(SunriseInventoryInitialDataRequestEvent ev, EntitySessionEventArgs args)
    {
        var userId = args.SenderSession.UserId;
        if (_nextInitialDataRequests.TryGetValue(userId, out var nextRequest) && nextRequest > _timing.CurTime)
            return;

        _nextInitialDataRequests[userId] = _timing.CurTime + InitialDataRequestCooldown;
        RunGuarded(SendInitialDataAsync(args.SenderSession, refresh: true), "initial data request", userId);
    }

    private void OnInventoryChanged(NetUserId userId)
    {
        // Менеджер может поднять событие из потока HTTP-запроса, поэтому обработка всегда переносится в главный.
        _task.RunOnMainThread(() => RunGuarded(PushInventoryChangeAsync(userId), "change push", userId));
    }

    /// <summary>
    /// Доставляет подключённому игроку изменившиеся записи владения, а при смене версии каталога — все данные.
    /// </summary>
    private async Task PushInventoryChangeAsync(NetUserId userId)
    {
        if (_manager is not { } manager ||
            !_player.TryGetSessionById(userId, out var session) ||
            !IsConnected(session))
        {
            return;
        }

        // Клиент, ещё не запрашивавший инвентарь, получит актуальные данные первым же запросом.
        if (!_sentCatalogVersions.TryGetValue(userId, out var sentVersion))
            return;

        if (manager.TryGetOwnership(userId, out var ownership) &&
            manager.TryGetAccount(userId, out var account) &&
            ownership.Catalog.Version == sentVersion &&
            !HasResumedProfileItems(userId, ownership))
        {
            _sentOwnerships[userId] = ownership;
            RaiseNetworkEvent(
                new SunriseInventoryEntriesChangedEvent(
                    ownership.GetEntriesArray(),
                    account.SponsorTier,
                    account.Balance,
                    account.Revision,
                    ownership.UtcNow),
                session);
            return;
        }

        await SendInitialDataAsync(session, refresh: false);
    }

    /// <summary>
    /// Стал ли снова доступен предмет из сохранённых раскладок. Клиент получил их урезанными
    /// и сам вернуть предмет не может: раскладки нужно прислать заново.
    /// </summary>
    private bool HasResumedProfileItems(NetUserId userId, SponsorInventoryOwnership ownership)
    {
        if (!_sentOwnerships.TryGetValue(userId, out var sent) ||
            !_profiles.TryGetValue(userId, out var stored))
        {
            return false;
        }

        foreach (var profile in stored.Values)
        {
            if (HasResumedItems(profile.Global, sent, ownership))
                return true;

            foreach (var selection in profile.Jobs.Values)
            {
                if (HasResumedItems(selection, sent, ownership))
                    return true;
            }
        }

        return false;
    }

    private static bool HasResumedItems(
        SunriseInventorySelection selection,
        SponsorInventoryOwnership sent,
        SponsorInventoryOwnership current)
    {
        foreach (var itemId in selection.SlotItems.Values)
        {
            if (!sent.IsItemAvailable(itemId) && current.IsItemAvailable(itemId))
                return true;
        }

        foreach (var itemId in selection.BagItems)
        {
            if (!sent.IsItemAvailable(itemId) && current.IsItemAvailable(itemId))
                return true;
        }

        return false;
    }

    [SubscribeNetworkEvent]
    private void OnPetSelected(SunriseInventoryPetSelectedEvent ev, EntitySessionEventArgs args)
    {
        TrySetPetSelection(args.SenderSession.UserId, ev.SelectedPetSelection);
    }

    [SubscribeNetworkEvent]
    private void OnInventoryProfileChanged(SunriseInventoryProfileChangedEvent ev, EntitySessionEventArgs args)
    {
        var session = args.SenderSession;
        if (_manager == null || _rateLimit.CountAction(session, ProfileRateLimitKey) != RateLimitStatus.Allowed)
            return;

        RunGuarded(TrySetInventoryProfileAsync(session, ev.Slot, ev.Profile), "profile save", session.UserId);
    }

    [SubscribeNetworkEvent]
    private void OnPurchaseRequest(SunriseInventoryPurchaseRequestEvent ev, EntitySessionEventArgs args)
    {
        RunGuarded(PurchaseAsync(args.SenderSession, ev), "purchase", args.SenderSession.UserId);
    }

    /// <summary>
    /// Отправляет клиенту каталог, записи владения и нормализованные раскладки.
    /// </summary>
    /// <param name="refresh">Запросить данные у сайта, если снимка владения ещё нет.</param>
    private async Task SendInitialDataAsync(ICommonSession session, bool refresh)
    {
        var userId = session.UserId;
        if (_manager is not { } manager)
        {
            SendInventoryUnavailable(session);
            return;
        }

        if (!manager.TryGetOwnership(userId, out _))
        {
            if (refresh)
            {
                await manager.RefreshAsync(userId, CancellationToken.None);
                if (!IsConnected(session))
                    return;
            }

            // Без снимка владения раскладки не читаются и не нормализуются.
            if (!manager.TryGetOwnership(userId, out _))
            {
                SendInventoryUnavailable(session);
                return;
            }
        }

        var stored = await GetStoredProfilesAsync(session);
        if (stored == null)
            return;

        // Снимок читается после всех ожиданий: за это время он мог смениться.
        if (!manager.TryGetOwnership(userId, out var ownership) ||
            !manager.TryGetAccount(userId, out var account))
        {
            SendInventoryUnavailable(session);
            return;
        }

        var profiles = GetNormalizedProfiles(session, stored, ownership);
        var catalog = ownership.Catalog;
        var data = new SponsorInventoryInitialData
        {
            CatalogVersion = catalog.Version,
            Items = catalog.GetItemsArray(),
            Packs = catalog.GetPacksArray(),
            Entries = ownership.GetEntriesArray(),
            SponsorTier = account.SponsorTier,
            Balance = account.Balance,
            Revision = account.Revision,
        };

        _sentCatalogVersions[userId] = catalog.Version;
        _sentOwnerships[userId] = ownership;
        RaiseNetworkEvent(new SunriseInventoryInitialDataEvent(data, profiles, ownership.UtcNow), session);
    }

    /// <summary>
    /// Нормализует раскладки игрока. Результат переиспользуется, пока не сменились снимок владения,
    /// префы и сохранённые раскладки: нормализация надевает предметы на куклу для каждой должности.
    /// </summary>
    private Dictionary<int, SunriseInventoryProfile> GetNormalizedProfiles(
        ICommonSession session,
        Dictionary<int, SunriseInventoryProfile> stored,
        SponsorInventoryOwnership ownership)
    {
        var userId = session.UserId;
        _preferences.TryGetCachedPreferences(userId, out var preferences);
        if (_normalizedProfiles.TryGetValue(userId, out var cached) &&
            cached.Ownership == ownership &&
            cached.Preferences == preferences)
        {
            return cached.Profiles;
        }

        var profiles = new Dictionary<int, SunriseInventoryProfile>();
        foreach (var (slot, profile) in stored)
        {
            var validProfile = NormalizeProfile(session, slot, profile, ownership);
            if (!validProfile.IsEmpty())
                profiles[slot] = validProfile;
        }

        _normalizedProfiles[userId] = new NormalizedProfiles(ownership, preferences, profiles);
        return profiles;
    }

    private void SendInventoryUnavailable(ICommonSession session)
    {
        _sentCatalogVersions[session.UserId] = null;
        RaiseNetworkEvent(
            new SunriseInventoryInitialDataEvent(null, new Dictionary<int, SunriseInventoryProfile>(), DateTime.UtcNow),
            session);
    }
}
