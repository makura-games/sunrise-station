using Content.Shared._Sunrise.TimeDilation;
using Content.Shared.Power.Components;
using Content.Shared.Weapons.Ranged.Components;

namespace Content.Shared.Power.EntitySystems;

public abstract partial class SharedBatterySystem
{
    [Dependency] private SharedTimeDilationSystem _timeDilation = default!;
    [Dependency] private EntityQuery<BatteryAmmoProviderComponent> _batteryAmmoQuery = default!;

    private void InitializeTimeDilation()
    {
        UpdatesAfter.Add(typeof(SharedTimeDilationSystem));
        SubscribeLocalEvent<BatterySelfRechargerComponent, TimeDilationTimerTickEvent>(OnTimeDilationTick);
        SubscribeLocalEvent<BatterySelfRechargerComponent, TimeDilationTimerSpeedChangedEvent>(OnTimeDilationSpeedChanged);
    }

    private float GetSelfRechargeRate(Entity<BatterySelfRechargerComponent> ent)
    {
        // Масштабируется вклад встроенной подзарядки, а вклад внешнего источника сохраняется.
        return _batteryAmmoQuery.HasComp(ent)
            ? ent.Comp.AutoRechargeRate * _timeDilation.GetTimerSpeed(ent)
            : ent.Comp.AutoRechargeRate;
    }

    private void OnTimeDilationSpeedChanged(
        Entity<BatterySelfRechargerComponent> ent,
        ref TimeDilationTimerSpeedChangedEvent args)
    {
        if (_batteryAmmoQuery.HasComp(ent))
            RefreshChargeRate(ent.Owner);
    }

    private void OnTimeDilationTick(Entity<BatterySelfRechargerComponent> ent, ref TimeDilationTimerTickEvent args)
    {
        var tickPeriod = _timing.TickPeriod;
        if (!_batteryAmmoQuery.HasComp(ent) || ent.Comp.NextAutoRecharge is not {} nextRecharge ||
            nextRecharge <= _timing.CurTime - tickPeriod)
            return;

        ent.Comp.NextAutoRecharge = nextRecharge + tickPeriod * (1f - args.Speed);
        Dirty(ent);
    }
}
