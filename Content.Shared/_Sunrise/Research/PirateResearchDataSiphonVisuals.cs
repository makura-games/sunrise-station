using Robust.Shared.Serialization;

namespace Content.Shared._Sunrise.Research;

[Serializable, NetSerializable]
public enum PirateResearchDataSiphonVisuals : byte
{
    State,
}

[Serializable, NetSerializable]
public enum PirateResearchDataSiphonVisualState : byte
{
    Off,
    Active,
    Destroyed,
}
