using System.Diagnostics.CodeAnalysis;
using System.Threading.Tasks;
using Content.Shared._Sunrise.PlayerCache;
using Content.Shared._Sunrise.SponsorInventory;
using Content.Sunrise.Interfaces.Shared;
using Robust.Shared.Network;
using Robust.Shared.Player;

namespace Content.Server._Sunrise.SponsorInventory;

public sealed partial class SunriseInventorySystem
{
    /// <summary>
    /// Проверяет и сохраняет раскладку спонсорского инвентаря для слота персонажа.
    /// </summary>
    public async Task<bool> TrySetInventoryProfileAsync(ICommonSession session, int slot, SunriseInventoryProfile profile)
    {
        if (!CanSetInventoryProfile(session, slot, out var ownership))
            return false;

        return await SetInventoryProfileAsync(session, slot, profile, ownership);
    }

    /// <summary>
    /// Сохраняет выбранного спонсорского питомца, если он доступен игроку.
    /// </summary>
    public bool TrySetPetSelection(NetUserId userId, string? petSelection)
    {
        if (!CanSetPetSelection(userId, petSelection))
            return false;

        SetPetSelection(userId, petSelection);
        return true;
    }

    private bool CanSetPetSelection(NetUserId userId, string? petSelection)
    {
        return string.IsNullOrEmpty(petSelection) ||
               petSelection.Length <= MaxPetSelectionIdLength &&
               _validation.ValidatePetSelection(petSelection, userId);
    }

    private void SetPetSelection(NetUserId userId, string? petSelection)
    {
        if (!_playerCache.TryGetCache(userId, out var cache))
            cache = new PlayerCacheData();

        cache.Pet = petSelection ?? string.Empty;
        _playerCache.SetCache(userId, cache);
    }

    private bool CanSetInventoryProfile(
        ICommonSession session,
        int slot,
        [NotNullWhen(true)] out SponsorInventoryOwnership? ownership)
    {
        ownership = null;

        // Без снимка владения раскладка не нормализуется и не сохраняется: иначе из неё пропали бы предметы игрока.
        return _manager != null &&
               slot is >= 0 and <= MaxInventoryProfileSlot &&
               _manager.TryGetOwnership(session.UserId, out ownership) &&
               _preferences.TryGetCachedPreferences(session.UserId, out var preferences) &&
               preferences.Characters.ContainsKey(slot);
    }

    private async Task<bool> SetInventoryProfileAsync(
        ICommonSession session,
        int slot,
        SunriseInventoryProfile profile,
        SponsorInventoryOwnership ownership)
    {
        var validProfile = NormalizeProfile(session, slot, profile, ownership);

        var stored = await GetStoredProfilesAsync(session);
        if (stored == null)
            return false;

        var storedProfile = validProfile.Clone();
        if (stored.TryGetValue(slot, out var previous))
            KeepSuspendedItems(storedProfile, previous, ownership);

        if (storedProfile.IsEmpty())
        {
            await _db.DeleteSponsorInventoryProfileAsync(session.UserId, slot);
        }
        else
        {
            await _db.SaveSponsorInventoryProfileAsync(
                session.UserId,
                slot,
                SunriseInventoryProfileJson.Serialize(storedProfile),
                Guid.NewGuid().ToString("N"),
                DateTimeOffset.UtcNow);
        }

        // Кэш вышедшего игрока уже очищен, записывать в него нельзя.
        if (!IsConnected(session))
            return true;

        if (storedProfile.IsEmpty())
            stored.Remove(slot);
        else
            stored[slot] = storedProfile;

        _normalizedProfiles.Remove(session.UserId);

        RaiseNetworkEvent(new SunriseInventoryProfileSyncedEvent(slot, validProfile), session);
        return true;
    }

    /// <summary>
    /// Убирает из раскладки предметы без действующей записи владения и те, что персонаж не может надеть.
    /// Возвращает копию: исходная раскладка не меняется.
    /// </summary>
    private SunriseInventoryProfile NormalizeProfile(
        ICommonSession session,
        int slot,
        SunriseInventoryProfile profile,
        SponsorInventoryOwnership ownership)
    {
        var validProfile = SunriseInventoryValidation.EnsureValid(profile, _prototype, ownership);
        return EnsureValidForCharacter(session, slot, validProfile, ownership.Catalog);
    }

    /// <summary>
    /// Возвращает в раскладку предметы прежней версии с приостановленной записью: клиент их не видит
    /// и при сохранении стёр бы, а после продления подписки или набора времени игры они снова нужны.
    /// </summary>
    private static void KeepSuspendedItems(
        SunriseInventoryProfile target,
        SunriseInventoryProfile previous,
        SponsorInventoryOwnership ownership)
    {
        KeepSuspendedItems(target.Global, previous.Global, ownership);

        foreach (var (jobId, previousSelection) in previous.Jobs)
        {
            var selection = target.Jobs.GetValueOrDefault(jobId) ?? new SunriseInventorySelection();
            KeepSuspendedItems(selection, previousSelection, ownership);
            if (!selection.IsEmpty())
                target.Jobs[jobId] = selection;
        }
    }

    private static void KeepSuspendedItems(
        SunriseInventorySelection target,
        SunriseInventorySelection previous,
        SponsorInventoryOwnership ownership)
    {
        foreach (var (slot, itemId) in previous.SlotItems)
        {
            if (!target.SlotItems.ContainsKey(slot) &&
                !target.SlotItems.ContainsValue(itemId) &&
                IsSuspended(itemId, ownership))
            {
                target.SlotItems[slot] = itemId;
            }
        }

        foreach (var itemId in previous.BagItems)
        {
            if (!target.BagItems.Contains(itemId) && IsSuspended(itemId, ownership))
                target.BagItems.Add(itemId);
        }
    }

    private static bool IsSuspended(string itemId, SponsorInventoryOwnership ownership)
    {
        if (!ownership.Catalog.TryGetItem(itemId, out _) || ownership.IsItemAvailable(itemId))
            return false;

        foreach (var entry in ownership.GetEntries(itemId))
        {
            if (entry.Status == SponsorInventoryEntryStatus.Suspended)
                return true;
        }

        return false;
    }

    private async Task ApplySelectedInventoryAsync(EntityUid mob, string? jobId, ICommonSession session)
    {
        var preferences = _preferences.GetPreferencesOrNull(session.UserId);
        if (preferences == null)
            return;

        var slot = preferences.SelectedCharacterIndex;
        var stored = await GetStoredProfilesAsync(session);
        if (stored == null || !stored.TryGetValue(slot, out var profile) || TerminatingOrDeleted(mob))
            return;

        TryApplyInventory(mob, profile, jobId, session);
    }

    /// <summary>
    /// Возвращает раскладки игрока из кэша или базы данных; null, если игрок вышел, пока шёл запрос.
    /// </summary>
    private async Task<Dictionary<int, SunriseInventoryProfile>?> GetStoredProfilesAsync(ICommonSession session)
    {
        var userId = session.UserId;
        if (_profiles.TryGetValue(userId, out var cached))
            return cached;

        var records = await _db.GetSponsorInventoryProfilesAsync(userId);
        if (!IsConnected(session))
            return null;

        // Параллельный запрос того же игрока мог заполнить кэш раньше.
        if (_profiles.TryGetValue(userId, out cached))
            return cached;

        var profiles = new Dictionary<int, SunriseInventoryProfile>();
        foreach (var (slot, record) in records)
        {
            if (!SunriseInventoryProfileJson.TryDeserialize(record.ProfileJson, out var profile))
            {
                Log.Warning($"Stored sponsor inventory profile for {userId} slot {slot} is malformed and was ignored");
                continue;
            }

            if (!profile.IsEmpty())
                profiles[slot] = profile;
        }

        _profiles[userId] = profiles;
        return profiles;
    }
}
