using Content.Shared._Sunrise.Research;
using Content.Shared.Research.Prototypes;
using Content.Shared.Stacks;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.Server._Sunrise.Research.Components;

/// <summary>
/// Stores configuration and persistent state for a pirate research data siphon.
/// </summary>
[RegisterComponent]
public sealed partial class PirateResearchDataSiphonComponent : Component
{
    [DataField]
    public float MaximumStationRange = 512f;

    [DataField]
    public TimeSpan CycleDuration = TimeSpan.FromSeconds(300);

    [DataField]
    public TimeSpan ToggleLockDuration = TimeSpan.FromSeconds(180);

    [DataField]
    public TimeSpan BatteryDuration = TimeSpan.FromSeconds(300);

    [DataField]
    public TimeSpan RechargeDuration = TimeSpan.FromSeconds(60);

    [DataField]
    public float ActivePowerLoad = 2500f;

    [DataField]
    public float IdlePowerLoad = 50f;

    [DataField]
    public int DamageThreshold = 300;

    [DataField]
    public int[] RepairPrices = [7500, 15000, 25000];

    /// <summary>
    /// Amount stolen from every station account during a successful cycle.
    /// </summary>
    [DataField]
    public int AccountTheftAmount = 2500;

    /// <summary>
    /// Cash reward added when a tier-one technology is stolen.
    /// </summary>
    [DataField]
    public int TierOneTechnologyReward = 7500;

    /// <summary>
    /// Cash reward added when a tier-two technology is stolen.
    /// </summary>
    [DataField]
    public int TierTwoTechnologyReward = 15000;

    /// <summary>
    /// Cash reward added when a tier-three or higher technology is stolen.
    /// </summary>
    [DataField]
    public int TierThreeTechnologyReward = 30000;

    /// <summary>
    /// Stack prototype used for cycle rewards.
    /// </summary>
    [DataField]
    public ProtoId<StackPrototype> RewardStack = "Credit";

    public float Charge = 1f;

    public TimeSpan LastChargeUpdate;

    public int CompletedRepairs;

    public HashSet<ProtoId<TechnologyPrototype>> PendingTechnologyReturns = [];

    public MapCoordinates? LastActivationAnnouncementPosition;

    public MapCoordinates? LastExactAnnouncementPosition;

    public PirateResearchDataSiphonBuiState? LastUiState;
}
