using System.Diagnostics.CodeAnalysis;
using System.Text.Json.Serialization;
using Robust.Shared.Maths;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Serialization;

namespace Content.Sunrise.Interfaces.Shared;

public interface ISharedSponsorsManager
{
    public void Initialize();

    public event Action? LoadedSponsorInfo;
    public event Action<List<SponsorInfo>>? LoadedSponsorTiers;
    public event Action<SponsorInventoryConfig>? LoadedSponsorInventoryConfig
    {
        add { }
        remove { }
    }
    public event Action<NetUserId, SponsorInventoryInitialData>? LoadedSponsorInventoryInitialData
    {
        add { }
        remove { }
    }

    // Client
    public List<string> GetClientPrototypes();
    public bool ClientAllowedRespawn();
    public bool ClientAllowedFlavor();
    public int ClientGetSizeFlavor();

    public bool ClientIsSponsor();
    public List<SponsorInfo> GetSponsorTiers();
    public string GetSponsorProjectName() => string.Empty;
    public SponsorInventoryConfig GetSponsorInventoryConfig() => new();
    public List<string> GetClientPurchasedInventoryItems() => [];
    public SponsorInventoryInitialData GetClientSponsorInventoryInitialData() => new();
    public IReadOnlyCollection<string> GetSponsorInventoryEntitlements(NetUserId userId) => [];

    // Server
    public bool TryGetPrototypes(NetUserId userId, [NotNullWhen(true)] out List<string>? prototypes);
    public bool TryGetOocTitle(NetUserId userId, [NotNullWhen(true)] out string? title);
    public bool TryGetOocColor(NetUserId userId, [NotNullWhen(true)] out Color? color);
    public bool TryGetSpawnEquipment(NetUserId userId, [NotNullWhen(true)] out string? spawnEquipment);
    public bool TryGetGhostThemes(NetUserId userId, [NotNullWhen(true)] out List<string>? ghostTheme);
    public bool TryGetBypassRoles(NetUserId userId, [NotNullWhen(true)] out List<string>? bypassRoles);
    public int GetSizeFlavor(NetUserId userId);
    public bool IsAllowedFlavor(NetUserId userId);
    public int GetExtraCharSlots(NetUserId userId);
    public bool HavePriorityJoin(NetUserId userId);
    public bool IsSponsor(NetUserId userId);
    public bool IsAllowedRespawn(NetUserId userId);
    public List<ICommonSession> PickPrioritySessions(List<ICommonSession> sessions, string roleId);
    public NetUserId? PickRoleSession(HashSet<NetUserId> users, string roleId);
    public bool TryGetPriorityGhostRoles(NetUserId userId, [NotNullWhen(true)] out List<string>? priorityAntags);
    public bool TryGetPriorityAntags(NetUserId userId, [NotNullWhen(true)] out List<string>? priorityAntags);
    public bool TryGetPriorityRoles(NetUserId userId, [NotNullWhen(true)] out List<string>? priorityRoles);
    public bool TryGetPets(NetUserId userId, [NotNullWhen(true)] out List<string>? petSelections);
    public int GetSponsorTier(NetUserId userId) => 0;

    public bool TryGetPurchasedInventoryItems(NetUserId userId, [NotNullWhen(true)] out List<string>? inventoryItems)
    {
        inventoryItems = null;
        return false;
    }

    /// <summary>
    /// Loads catalog, ownership, profile, and revision data for the sponsor inventory UI.
    /// </summary>
    public ValueTask<SponsorInventoryInitialData> GetSponsorInventoryInitialDataAsync(
        NetUserId userId,
        CancellationToken cancel = default)
    {
        var config = GetSponsorInventoryConfig();
        var ownedItemIds = TryGetPurchasedInventoryItems(userId, out var items) && items != null
            ? items.ToArray()
            : Array.Empty<string>();

        return ValueTask.FromResult(new SponsorInventoryInitialData
        {
            CatalogVersion = config.Version,
            SponsorTier = GetSponsorTier(userId),
            Entitlements = GetSponsorInventoryEntitlements(userId).ToArray(),
            OwnedItemIds = ownedItemIds,
        });
    }

    /// <summary>
    /// Loads a saved sponsor inventory profile for a character slot.
    /// </summary>
    public ValueTask<SponsorInventoryProfileInfo?> GetSponsorInventoryProfileAsync(
        NetUserId userId,
        int slot,
        CancellationToken cancel = default)
    {
        return ValueTask.FromResult<SponsorInventoryProfileInfo?>(null);
    }

    /// <summary>
    /// Persists a server-validated sponsor inventory profile for a character slot.
    /// </summary>
    public ValueTask<SponsorInventoryProfileSaveResult> SaveSponsorInventoryProfileAsync(
        NetUserId userId,
        int slot,
        SponsorInventoryProfileInfo profile,
        CancellationToken cancel = default)
    {
        return ValueTask.FromResult(new SponsorInventoryProfileSaveResult
        {
            Profile = profile,
        });
    }

    /// <summary>
    /// Purchases one sponsor inventory item or pack through the backing sponsor service.
    /// </summary>
    public ValueTask<SponsorInventoryPurchaseResult> PurchaseSponsorInventoryItemAsync(
        NetUserId userId,
        SponsorInventoryPurchaseRequest request,
        CancellationToken cancel = default)
    {
        return ValueTask.FromResult(new SponsorInventoryPurchaseResult
        {
            Success = false,
            Error = "not-implemented",
        });
    }

    public void Update();
}

[Serializable, NetSerializable]
public sealed class SponsorInfo
{
    [JsonPropertyName("tier")]
    public int Tier { get; set; }

    /// <summary>
    /// Optional out-of-character title granted by the sponsor tier.
    /// </summary>
    [JsonPropertyName("title")]
    public string? Title { get; set; }

    /// <summary>
    /// Optional out-of-character chat color granted by the sponsor tier.
    /// </summary>
    [JsonPropertyName("oocColor")]
    public string? OOCColor { get; set; }

    [JsonPropertyName("priorityJoin")]
    public bool HavePriorityJoin { get; set; } = false;

    [JsonPropertyName("extraSlots")]
    public int ExtraSlots { get; set; }

    [JsonPropertyName("allowedRespawn")]
    public bool AllowedRespawn { get; set; } = false;

    [JsonPropertyName("allowedFlavor")]
    public bool AllowedFlavor { get; set; } = false;

    [JsonPropertyName("sizeFlavor")]
    public int SizeFlavor { get; set; }

    [JsonPropertyName("isTechnical")]
    public bool IsTechnical { get; set; } = false;

    [JsonPropertyName("ghostThemes")]
    public string[] GhostThemes { get; set; } = [];

    [JsonPropertyName("pets")]
    public string[] Pets { get; set; } = [];

    /// <summary>
    /// Optional starting equipment prototype granted by the sponsor tier.
    /// </summary>
    [JsonPropertyName("spawnEquipment")]
    public string? SpawnEquipment { get; set; }

    [JsonPropertyName("allowedMarkings")]
    public string[] AllowedMarkings { get; set; } = [];

    [JsonPropertyName("allowedVoices")]
    public string[] AllowedVoices { get; set; } = [];

    [JsonPropertyName("allowedSpecies")]
    public string[] AllowedSpecies { get; set; } = [];

    [JsonPropertyName("openAntags")]
    public string[] OpenAntags { get; set; } = [];

    [JsonPropertyName("openRoles")]
    public string[] OpenRoles { get; set; } = [];

    [JsonPropertyName("openGhostRoles")]
    public string[] OpenGhostRoles { get; set; } = [];

    [JsonPropertyName("priorityAntags")]
    public string[] PriorityAntags { get; set; } = [];

    [JsonPropertyName("priorityRoles")]
    public string[] PriorityRoles { get; set; } = [];

    [JsonPropertyName("priorityGhostRoles")]
    public string[] PriorityGhostRoles { get; set; } = [];

    [JsonPropertyName("BypassRoles")]
    public string[] BypassRoles { get; set; } = [];
}
