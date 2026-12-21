using Content.Server._Sunrise.Research.Components;
using Content.Server.Power.Components;
using Content.Shared.Power;

namespace Content.Server._Sunrise.Research.Systems;

public sealed partial class PirateResearchDataSiphonSystem
{
    private void InitializePower()
    {
        SubscribeLocalEvent<PirateResearchDataSiphonComponent, PowerChangedEvent>(OnPowerChanged);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var query = EntityQueryEnumerator<
            PirateResearchDataSiphonComponent,
            ActivePirateResearchDataSiphonComponent,
            ApcPowerReceiverComponent>();
        while (query.MoveNext(out var uid, out var siphon, out var active, out var power))
        {
            if (power.Powered)
            {
                siphon.Charge = MathF.Min(1f,
                    siphon.Charge + frameTime / (float) siphon.RechargeDuration.TotalSeconds);
            }
            else
            {
                siphon.Charge = MathF.Max(0f,
                    siphon.Charge - frameTime / (float) siphon.BatteryDuration.TotalSeconds);
            }

            siphon.LastChargeUpdate = _timing.CurTime;
            if (!power.Powered && siphon.Charge <= 0f)
            {
                Deactivate((uid, siphon));
                continue;
            }

            if (_timing.CurTime < active.CycleEndsAt)
                continue;

            if (!IsWithinStationRange((uid, siphon)))
            {
                Deactivate((uid, siphon));
                continue;
            }

            TryRunCycle((uid, siphon, active));
            active.CycleEndsAt = _timing.CurTime + siphon.CycleDuration;
        }

        UpdateOpenUserInterfaces();
    }

    private float GetEffectiveInactiveCharge(PirateResearchDataSiphonComponent siphon, bool powered)
    {
        if (!powered || siphon.RechargeDuration <= TimeSpan.Zero)
            return siphon.Charge;

        var elapsed = Math.Max(0d, (_timing.CurTime - siphon.LastChargeUpdate).TotalSeconds);
        return MathF.Min(1f, siphon.Charge + (float) (elapsed / siphon.RechargeDuration.TotalSeconds));
    }

    private void NormalizeInactiveCharge(PirateResearchDataSiphonComponent siphon, bool powered)
    {
        siphon.Charge = GetEffectiveInactiveCharge(siphon, powered);
        siphon.LastChargeUpdate = _timing.CurTime;
    }

    private void OnPowerChanged(Entity<PirateResearchDataSiphonComponent> siphon, ref PowerChangedEvent args)
    {
        if (HasComp<ActivePirateResearchDataSiphonComponent>(siphon))
        {
            siphon.Comp.LastChargeUpdate = _timing.CurTime;
            return;
        }

        if (!args.Powered)
            NormalizeInactiveCharge(siphon.Comp, powered: true);
        else
            siphon.Comp.LastChargeUpdate = _timing.CurTime;
    }
}
