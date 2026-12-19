using Robust.Shared.Serialization;

namespace Content.Shared._Sunrise.ClockworkCult;

/// <summary>
/// Именованные стадии обратного отсчёта Ковчега.
/// </summary>
[Serializable, NetSerializable]
public enum ClockworkArkStage : byte
{
    Dormant,
    Invocation,
    Charging,
    Opening,
}
