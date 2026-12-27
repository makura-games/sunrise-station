using Content.Shared.Silicons.Borgs.Components;

namespace Content.Server.Silicons.Borgs;

public sealed partial class BorgSystem
{
    internal bool HasReportedBrain(BorgChassisComponent chassis, BorgTransponderComponent transmitter)
    {
        return !transmitter.FakeDisabled && CheckBrain(chassis.BrainEntity);
    }

    internal bool CanDisableBorg(BorgChassisComponent chassis, BorgTransponderComponent transmitter)
    {
        return !transmitter.DisableProof && transmitter.NextDisable == null && !transmitter.FakeDisabling &&
               HasReportedBrain(chassis, transmitter);
    }
}
