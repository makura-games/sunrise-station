using Content.Shared._Sunrise.Power.Components;
using Content.Shared.Power.Components;

// ReSharper disable once CheckNamespace
namespace Content.Shared.Power.EntitySystems;

public abstract partial class SharedBatterySystem
{
    private void OnBatteryAfterAutoHandleState(Entity<BatteryComponent> ent, ref AfterAutoHandleStateEvent args)
    {
        UpdateActiveBattery(ent);
    }

    private static bool NeedsActiveBatteryUpdate(BatteryComponent battery)
    {
        if (battery.ChargeRate > 0f)
            return battery.State != BatteryState.Full;

        if (battery.ChargeRate < 0f)
            return battery.MaxCharge > 0f && battery.State != BatteryState.Empty;

        return false;
    }

    protected void UpdateActiveBattery(Entity<BatteryComponent> ent)
    {
        if (NeedsActiveBatteryUpdate(ent.Comp))
            EnsureComp<ActiveBatteryComponent>(ent);
        else
            RemCompDeferred<ActiveBatteryComponent>(ent);
    }
}
