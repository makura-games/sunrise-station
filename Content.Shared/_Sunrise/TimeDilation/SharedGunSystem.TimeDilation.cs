using Content.Shared._Sunrise.TimeDilation;
using Content.Shared.Weapons.Ranged.Components;

namespace Content.Shared.Weapons.Ranged.Systems;

public abstract partial class SharedGunSystem
{
    private void InitializeTimeDilation()
    {
        UpdatesAfter.Add(typeof(SharedTimeDilationSystem));
        SubscribeLocalEvent<GunComponent, TimeDilationTimerTickEvent>(OnGunTimeDilationTick);
        SubscribeLocalEvent<BallisticAmmoSelfRefillerComponent, TimeDilationTimerTickEvent>(OnBallisticTimeDilationTick);
    }

    private void OnGunTimeDilationTick(Entity<GunComponent> ent, ref TimeDilationTimerTickEvent args)
    {
        var tickPeriod = Timing.TickPeriod;
        if (ent.Comp.NextFire <= Timing.CurTime - tickPeriod)
            return;

        ent.Comp.NextFire += tickPeriod * (1f - args.Speed);
        DirtyField(ent.AsNullable(), nameof(GunComponent.NextFire));
    }

    private void OnBallisticTimeDilationTick(
        Entity<BallisticAmmoSelfRefillerComponent> ent,
        ref TimeDilationTimerTickEvent args)
    {
        var tickPeriod = Timing.TickPeriod;
        if (!ent.Comp.AutoRefill || ent.Comp.NextAutoRefill <= Timing.CurTime - tickPeriod)
            return;

        ent.Comp.NextAutoRefill += tickPeriod * (1f - args.Speed);
        DirtyField(ent, ent.Comp, nameof(BallisticAmmoSelfRefillerComponent.NextAutoRefill));
    }
}
