using Robust.Shared.Serialization;

namespace Content.Shared._Sunrise.ClockworkCult;

[NetSerializable, Serializable]
public enum ClockworkCultStage : byte
{
    Asleep = 0,
    DemandsPower = 1,
    NeedHeart = 2,
    BreakSeals = 3,
    NeedsSummoning = 4,
    SummoningArk = 5,
    HasRisen = 6,
    HasFallen = 7
}
