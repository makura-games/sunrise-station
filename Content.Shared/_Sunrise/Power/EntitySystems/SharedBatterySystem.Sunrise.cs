using Content.Shared.Power.Components;

// ReSharper disable once CheckNamespace
namespace Content.Shared.Power.EntitySystems;

public abstract partial class SharedBatterySystem
{
    [Dependency] private EntityQuery<BatteryComponent> _batteryQuery = default!;

    private readonly HashSet<EntityUid> _activeBatteries = new();
    private readonly List<EntityUid> _activeBatteriesBuffer = new();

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

    protected void UpdateActiveBattery(Entity<BatteryComponent> ent, bool allowRemoveByState = true)
    {
        if (TerminatingOrDeleted(ent.Owner))
        {
            _activeBatteries.Remove(ent.Owner);
            return;
        }

        // При смене ChargeRate состояние State может быть устаревшим до ближайшего UpdateState.
        var active = allowRemoveByState
            ? NeedsActiveBatteryUpdate(ent.Comp)
            : ent.Comp.ChargeRate != 0f;

        if (active)
            _activeBatteries.Add(ent.Owner);
        else
            _activeBatteries.Remove(ent.Owner);
    }

    private void UpdateActiveBatteries()
    {
        if (_activeBatteries.Count == 0)
            return;

        _activeBatteriesBuffer.Clear();
        _activeBatteriesBuffer.AddRange(_activeBatteries);

        for (var i = 0; i < _activeBatteriesBuffer.Count; i++)
        {
            var uid = _activeBatteriesBuffer[i];
            if (!_batteryQuery.TryComp(uid, out var battery))
            {
                _activeBatteries.Remove(uid);
                continue;
            }

            if (Paused(uid))
                continue;

            UpdateState((uid, battery));
        }

        _activeBatteriesBuffer.Clear();
    }
}
