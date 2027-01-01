using Content.Shared.Trigger.Components;
using Content.Shared.Trigger.Systems;
using Robust.Shared.Spawners;

namespace Content.Shared._Sunrise.TimeDilation;

public sealed partial class SharedTimeDilationSystem
{
    [Dependency] private TriggerSystem _triggers = default!;
    [Dependency] private EntityQuery<ActiveTimerTriggerComponent> _activeTimerQuery = default!;
    [Dependency] private EntityQuery<TimerTriggerComponent> _timerQuery = default!;
    [Dependency] private EntityQuery<TimedDespawnComponent> _despawnQuery = default!;
    [Dependency] private EntityQuery<TimeDilationFieldComponent> _fieldQuery = default!;

    private void InitializeTimers()
    {
        UpdatesBefore.Add(typeof(TriggerSystem));
        UpdatesBefore.Add(typeof(SharedTimedDespawnSystem));
    }

    /// <summary>Возвращает действующую скорость таймеров и автономных процессов сущности.</summary>
    public float GetTimerSpeed(EntityUid uid) =>
        _activeClocks > 0 && _dilationQuery.TryComp(uid, out var dilation) && IsActive(uid, dilation) ? dilation.TimerSpeed : 1f;

    private void RaiseTimerSpeedChanged(EntityUid uid)
    {
        var ev = new TimeDilationTimerSpeedChangedEvent();
        RaiseLocalEvent(uid, ref ev);
    }

    private void ExtendTimers(EntityUid uid, TimeDilationComponent dilation, float frameTime)
    {
        if (dilation.TimerSpeed == 1f || !IsActive(uid, dilation))
            return;

        var ev = new TimeDilationTimerTickEvent(dilation.TimerSpeed);
        RaiseLocalEvent(uid, ref ev);

        var compensatedFraction = 1f - dilation.TimerSpeed;
        // Источники поля живут по обычному времени даже при перекрытии нескольких полей.
        if ((_net.IsServer || IsClientSide(uid) && _timing.IsFirstTimePredicted) &&
            !_fieldQuery.HasComp(uid) && !_audioQuery.HasComp(uid) &&
            _despawnQuery.TryComp(uid, out var despawn))
            despawn.Lifetime += frameTime * compensatedFraction;

        if (!_timerQuery.TryComp(uid, out var timer))
            return;

        // Срок срабатывания задан в игровом времени с точностью до тика.
        var delay = _timing.TickPeriod * compensatedFraction;
        if (_triggers.TryDelay((uid, timer), delay) && _net.IsServer)
            timer.NextBeep += delay;
    }
}
