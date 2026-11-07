using Content.Shared._Sunrise.ClockworkCult;
using Content.Shared._Sunrise.FactionWorkshop;
using Robust.Shared.Audio;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.Server._Sunrise.ClockworkCult.GameRule;

[RegisterComponent]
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

    [DataField]
    public bool IsRevealed = false;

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
    public SoundSpecifier RiseSound = new SoundPathSpecifier("/Audio/_Sunrise/ClockworkCult/clockcult.ogg");

    [DataField]
    public EntProtoId? ConversionItem = "SunriseClockworkSlab";

    /// <summary>
    /// ID фракции мастерской для культа Ратвара.
    /// </summary>
    [DataField]
    public ProtoId<SunriseFactionPrototype> WorkshopFactionId = "Clockwork";

    /// <summary>
    /// Порог экипажа для режима низкой популяции.
    /// </summary>
    [DataField]
    public int LowpopThreshold = 70;

    [DataField]
    public int LowpopPowerPerCrew = 26;

    [DataField]
    public int HighpopPowerPerCrew = 18;

    [DataField]
    public float LowpopPowerRevealRatio = 0.7f;

    [DataField]
    public float HighpopPowerRevealRatio = 0.5f;

    [DataField]
    public float LowpopCrewRevealRatio = 0.35f;

    [DataField]
    public float HighpopCrewRevealRatio = 0.25f;

    public int ClockerGoal
    {
        get => CultistsGoal;
        set => CultistsGoal = value;
    }

    public bool PowerRevealed
    {
        get => IsRevealed;
        set => IsRevealed = value;
    }

    public bool CrewRevealed
    {
        get => IsRevealed;
        set => IsRevealed = value;
    }

    public bool HasRisen => Stage == ClockworkCultStage.HasRisen;
}
