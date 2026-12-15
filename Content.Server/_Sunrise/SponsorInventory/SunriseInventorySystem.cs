using System.Threading.Tasks;
using Content.Server._Sunrise.PlayerCache;
using Content.Server._Sunrise.SponsorValidation;
using Content.Server.Database;
using Content.Server.Players.RateLimiting;
using Content.Server.Preferences.Managers;
using Content.Server.Station.Systems;
using Content.Shared._Sunrise.Humanoid;
using Content.Shared._Sunrise.SponsorInventory;
using Content.Shared._Sunrise.SunriseCCVars;
using Content.Shared.Body;
using Content.Shared.Humanoid;
using Content.Shared.Players.RateLimiting;
using Content.Shared.Preferences;
using Content.Sunrise.Interfaces.Shared;
using Robust.Server.Player;
using Robust.Shared.Asynchronous;
using Robust.Shared.Configuration;
using Robust.Shared.Enums;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._Sunrise.SponsorInventory;

/// <summary>
/// Серверная выдача, проверка и хранение раскладок спонсорского инвентаря.
/// </summary>
public sealed partial class SunriseInventorySystem : SharedSunriseInventorySystem
{
    [Dependency] private IPrototypeManager _prototype = default!;
    [Dependency] private HumanoidProfileSystem _humanoidProfile = default!;
    [Dependency] private SharedVisualBodySystem _visualBody = default!;
    [Dependency] private SunriseHumanoidProfileSystem _sunriseProfile = default!;
    [Dependency] private StationSpawningSystem _spawn = default!;
    [Dependency] private PlayerCacheManager _playerCache = default!;
    [Dependency] private SponsorValidationSystem _validation = default!;
    [Dependency] private IServerPreferencesManager _preferences = default!;
    [Dependency] private IServerDbManager _db = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private ITaskManager _task = default!;
    [Dependency] private PlayerRateLimitManager _rateLimit = default!;
    [Dependency] private SponsorExclusiveSpawnGuardSystem _spawnGuard = default!;

    private const string PurchaseRateLimitKey = "SponsorInventoryPurchase";
    private const string ProfileRateLimitKey = "SponsorInventoryProfile";
    private const int MaxInventoryProfileSlot = 256;
    private const int MaxIdempotencyKeyLength = 64;
    private const int MaxPetSelectionIdLength = 128;
    private static readonly TimeSpan InitialDataRequestCooldown = TimeSpan.FromSeconds(1);

    /// <summary>
    /// Раскладки игроков в том виде, в каком они лежат в базе данных; нормализуются при каждом использовании.
    /// </summary>
    private readonly Dictionary<NetUserId, Dictionary<int, SunriseInventoryProfile>> _profiles = new();

    /// <summary>
    /// Версия каталога, отправленная клиенту последней; null, если клиенту сообщили о недоступности инвентаря.
    /// </summary>
    private readonly Dictionary<NetUserId, string?> _sentCatalogVersions = new();

    /// <summary>
    /// Снимок владения, по которому клиенту последний раз отправлены записи.
    /// </summary>
    private readonly Dictionary<NetUserId, SponsorInventoryOwnership> _sentOwnerships = new();

    private readonly Dictionary<NetUserId, NormalizedProfiles> _normalizedProfiles = new();
    private readonly Dictionary<NetUserId, TimeSpan> _nextInitialDataRequests = new();
    private readonly HashSet<NetUserId> _purchasesInFlight = new();
    private IServerSponsorInventoryManager? _manager;

    public override void Initialize()
    {
        base.Initialize();

        _rateLimit.Register(
            PurchaseRateLimitKey,
            new RateLimitRegistration(
                SunriseCCVars.SponsorInventoryPurchaseRateLimitPeriod,
                SunriseCCVars.SponsorInventoryPurchaseRateLimitCount,
                null));
        _rateLimit.Register(
            ProfileRateLimitKey,
            new RateLimitRegistration(
                SunriseCCVars.SponsorInventoryProfileRateLimitPeriod,
                SunriseCCVars.SponsorInventoryProfileRateLimitCount,
                null));
        _player.PlayerStatusChanged += OnPlayerStatusChanged;

        IoCManager.Instance!.TryResolveType<IServerSponsorInventoryManager>(out var manager);
        SetInventoryManager(manager);
    }

    public override void Shutdown()
    {
        base.Shutdown();

        _player.PlayerStatusChanged -= OnPlayerStatusChanged;
        SetInventoryManager(null);
        _profiles.Clear();
        _sentCatalogVersions.Clear();
        _sentOwnerships.Clear();
        _normalizedProfiles.Clear();
        _nextInitialDataRequests.Clear();
        _purchasesInFlight.Clear();
    }

    /// <summary>
    /// Задаёт источник каталога и владения. Без него система не выдаёт предметы и отклоняет покупки.
    /// Отдельный метод нужен интеграционным тестам: в общий пул серверов нельзя добавить регистрацию IoC.
    /// </summary>
    public void SetInventoryManager(IServerSponsorInventoryManager? manager)
    {
        _manager?.InventoryChanged -= OnInventoryChanged;

        _manager = manager;

        _manager?.InventoryChanged += OnInventoryChanged;
    }

    /// <summary>
    /// Запускает асинхронную обработку так, чтобы её исключение попало в журнал, а не осталось необработанным.
    /// </summary>
    private async void RunGuarded(Task task, string operation, NetUserId userId)
    {
        try
        {
            await task;
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception e)
        {
            Log.Error($"Sponsor inventory {operation} failed for {userId}: {e}");
        }
    }

    private static bool IsConnected(ICommonSession session)
    {
        return session.Status != SessionStatus.Disconnected;
    }

    private sealed record NormalizedProfiles(
        SponsorInventoryOwnership Ownership,
        PlayerPreferences? Preferences,
        Dictionary<int, SunriseInventoryProfile> Profiles);
}
