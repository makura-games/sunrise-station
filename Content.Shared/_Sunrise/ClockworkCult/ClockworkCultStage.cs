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
    HasRisen = 5,
    HasFallen = 6
}
