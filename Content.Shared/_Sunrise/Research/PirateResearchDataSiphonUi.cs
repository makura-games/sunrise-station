using Content.Shared.Power;
using Robust.Shared.Serialization;

namespace Content.Shared._Sunrise.Research;

[Serializable, NetSerializable]
public enum PirateResearchDataSiphonUiKey : byte
{
    Key,
}

[Serializable, NetSerializable]
public sealed class SetPirateResearchDataSiphonEnabledMessage(bool enabled) : BoundUserInterfaceMessage
{
    public bool Enabled = enabled;
}

[Serializable, NetSerializable]
public sealed class PirateResearchDataSiphonBuiState(
    bool enabled,
    byte charge,
    PowerChargePowerStatus powerStatus,
    short powerDraw,
    short powerDrawMax,
    short batteryEtaSeconds,
    short cycleEtaSeconds,
    short cooldownEtaSeconds,
    PirateResearchDataSiphonStatus status) : BoundUserInterfaceState
{
    public bool Enabled = enabled;
    public byte Charge = charge;
    public PowerChargePowerStatus PowerStatus = powerStatus;
    public short PowerDraw = powerDraw;
    public short PowerDrawMax = powerDrawMax;
    public short BatteryEtaSeconds = batteryEtaSeconds;
    public short CycleEtaSeconds = cycleEtaSeconds;
    public short CooldownEtaSeconds = cooldownEtaSeconds;
    public PirateResearchDataSiphonStatus Status = status;
}

[Serializable, NetSerializable]
public enum PirateResearchDataSiphonStatus : byte
{
    Off,
    Active,
    Destroyed,
    AwaitingPayment,
}
