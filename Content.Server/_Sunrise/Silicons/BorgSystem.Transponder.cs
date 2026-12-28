using Content.Shared._Sunrise.Silicons;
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

    internal bool IsReportedLocked(EntityUid borg, BorgTransponderComponent transmitter)
    {
        return HasComp<BorgLockdownComponent>(borg) || transmitter.FakeLocked;
    }

    internal void SetFakeLocked(Entity<BorgTransponderComponent> ent, bool locked)
    {
        ent.Comp.FakeLocked = locked;
    }

    internal void ResetFakeState(Entity<BorgTransponderComponent> ent)
    {
        if (ent.Comp.FakeDisabling)
            ent.Comp.NextDisable = null;

        ent.Comp.FakeDisabling = false;
        ent.Comp.FakeDisabled = false;
        ent.Comp.FakeLocked = false;
    }
}
