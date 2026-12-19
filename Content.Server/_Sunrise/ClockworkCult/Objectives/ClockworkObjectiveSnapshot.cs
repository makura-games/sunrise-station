using Content.Shared._Sunrise.ClockworkCult;

namespace Content.Server._Sunrise.ClockworkCult.Objectives;

/// <summary>Снимок текущих порогов и состояния ритуала для отображения целей.</summary>
public readonly record struct ClockworkObjectiveSnapshot(
    int Power, int PowerGoal, bool PowerReached,
    int Cultists, int CultistsGoal, bool CultistsReached,
    int Beacons, int BeaconGoal, bool BeaconsReached,
    int RemainingSeals, int TotalSeals, ClockworkCultStage Stage);
