using Content.Shared.DoAfter;
using Robust.Shared.Serialization;

namespace Content.Shared._Sunrise.Missions;

[Serializable, NetSerializable]
public enum MissionTargetVisuals : byte
{
    State,
}

/// <summary>
/// Внешний вид цели, которую нужно настроить на месте.
/// </summary>
[Serializable, NetSerializable]
public enum MissionTargetState : byte
{
    Idle,
    Working,
    Done,
}

/// <summary>
/// Игрок закончил настраивать цель миссии.
/// </summary>
[Serializable, NetSerializable]
public sealed partial class MissionTargetActivateDoAfterEvent : SimpleDoAfterEvent;
