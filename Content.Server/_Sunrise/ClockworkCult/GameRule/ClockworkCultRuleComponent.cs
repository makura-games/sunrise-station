using Content.Shared._Sunrise.ClockworkCult;
using Content.Shared._Sunrise.FactionWorkshop;
using Content.Shared.NPC.Prototypes;
using Robust.Shared.Audio;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Server._Sunrise.ClockworkCult.GameRule;

[RegisterComponent, AutoGenerateComponentPause]
public sealed partial class ClockworkCultRuleComponent : Component
{
    [DataField]
    public int ClockworkPower = 0;

    [DataField]
    public int PowerGoal = 2000;

    [DataField]
    public int CultistsGoal = 6;

    [DataField]
    public int BeaconGoal = 3;

    [DataField]
    public int RevealPowerThreshold = 1000;

    [DataField]
    public int RevealCrewThreshold = 4;

    /// <summary>
    /// Whether Power Reveal (glowing hands at ~67% power goal) has been triggered.
    /// </summary>
    [DataField]
    public bool PowerRevealed;

    /// <summary>
    /// Whether Crew Reveal (halo + CentComm announcement) has been triggered.
    /// </summary>
    [DataField]
    public bool CrewRevealed;

    /// <summary>
    /// Whether Power Reveal visuals have already been applied to cultists.
    /// </summary>
    [DataField]
    public bool PowerVisualApplied;

    /// <summary>
    /// Whether Crew Reveal visuals have already been applied to cultists.
    /// </summary>
    [DataField]
    public bool CrewVisualApplied;

    /// <summary>
    /// Delay between triggering a reveal and applying its visual overlay to cultists.
    /// </summary>
    [DataField]
    public TimeSpan RevealVisualDelay = TimeSpan.FromSeconds(20);

    /// <summary>
    /// Scheduled time when Power Reveal visuals will be applied to cultists.
    /// </summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan? PowerRevealVisualTime;

    /// <summary>
    /// Scheduled time when Crew Reveal visuals will be applied to cultists.
    /// </summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan? CrewRevealVisualTime;

    /// <summary>
    /// Next scheduled time for periodic stage progression checks.
    /// </summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan NextUpdateTime;

    /// <summary>
    /// Interval between periodic stage progression checks.
    /// </summary>
    [DataField]
    public TimeSpan UpdateInterval = TimeSpan.FromSeconds(1);

    /// <summary>
    /// Whether the power goal milestone has been reached and announced.
    /// </summary>
    [DataField]
    public bool PowerGoalReached = false;

    /// <summary>
    /// Whether the beacon goal milestone has been reached and announced.
    /// </summary>
    [DataField]
    public bool BeaconGoalReached = false;

    /// <summary>
    /// Whether the cultist goal milestone has been reached and announced.
    /// </summary>
    [DataField]
    public bool CultistGoalReached = false;

    public List<(string Name, EntityCoordinates Coords)> RitualZones = new();

    [DataField]
    public ClockworkCultStage Stage = ClockworkCultStage.DemandsPower;

    [DataField]
    public int RemainingSeals = 3;

    public EntityUid? ActiveHeart;

    public EntityUid? ActiveArk;

    [DataField]
    public SoundSpecifier GreetingSound = new SoundPathSpecifier("/Audio/_Sunrise/ClockworkCult/clockcult.ogg");

    [DataField]
    public SoundSpecifier RiseSound = new SoundPathSpecifier("/Audio/_Sunrise/ClockworkCult/ratvar_rises.ogg");

    [DataField]
    public SoundSpecifier? PowerRevealSound = new SoundPathSpecifier("/Audio/_Sunrise/ClockworkCult/ratvar_reveal.ogg");

    [DataField]
    public SoundSpecifier? CrewRevealSound = new SoundPathSpecifier("/Audio/_Sunrise/ClockworkCult/ratvar_reveal.ogg");

    [DataField]
    public EntProtoId? ConversionItem = "SunriseClockworkSlab";

    /// <summary>
    /// NPC faction ID assigned to Clockwork cultists.
    /// </summary>
    [DataField]
    public ProtoId<NpcFactionPrototype> ClockworkFactionId = "ClockworkCult";

    /// <summary>
    /// Station crew NPC faction ID removed from cultists.
    /// </summary>
    [DataField]
    public ProtoId<NpcFactionPrototype> NanoTrasenFactionId = "NanoTrasen";

    /// <summary>
    /// Workshop faction ID for the Ratvar cult.
    /// </summary>
    [DataField]
    public ProtoId<SunriseFactionPrototype> WorkshopFactionId = "Clockwork";

    /// <summary>
    /// Base power goal added before scaling by crew count.
    /// </summary>
    [DataField]
    public int BasePowerGoal = 120;

    /// <summary>
    /// Fraction of PowerGoal required to trigger Power Reveal (~67% in Paradise DM).
    /// </summary>
    [DataField]
    public float PowerRevealRatio = 0.67f;

    /// <summary>
    /// Fraction of PowerGoal consumed when transitioning to NeedHeart stage.
    /// </summary>
    [DataField]
    public float NeedHeartPowerCostRatio = 0.6f;

    /// <summary>
    /// Number of ritual zones selected on station for summoning the Heart of Ratvar.
    /// </summary>
    [DataField]
    public int RitualZonesCount = 3;

    [DataField]
    public int MinBeaconGoal = 3;

    [DataField]
    public int MinCultistsGoal = 2;

    [DataField]
    public int MinRevealCrewThreshold = 3;

    /// <summary>
    /// Crew count threshold below which lowpop scaling is used.
    /// </summary>
    [DataField]
    public int LowpopThreshold = 70;

    [DataField]
    public int LowpopPowerPerCrew = 26;

    [DataField]
    public int HighpopPowerPerCrew = 18;

    [DataField]
    public float LowpopCrewRevealRatio = 0.35f;

    [DataField]
    public float HighpopCrewRevealRatio = 0.25f;

    public int ClockerGoal
    {
        get => CultistsGoal;
        set => CultistsGoal = value;
    }

    public bool IsRevealed => PowerRevealed || CrewRevealed;

    public bool HasRisen => Stage == ClockworkCultStage.HasRisen;
}
