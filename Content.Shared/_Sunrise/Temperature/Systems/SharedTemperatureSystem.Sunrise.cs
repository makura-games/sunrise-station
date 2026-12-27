using Content.Shared.Temperature.Components;

// ReSharper disable once CheckNamespace
namespace Content.Shared.Temperature.Systems;

/// <summary>
/// Пересчитывает замедление от холода после восстановления испорченной температуры.
/// </summary>
public abstract partial class SharedTemperatureSystem
{
    [Dependency] private EntityQuery<TemperatureSpeedComponent> _temperatureSpeedQuery = default!;

    /// <summary>
    /// Заново подбирает замедление по температуре. Нужно, когда прошлая температура испорчена
    /// и по ней нельзя понять, какой порог пройден.
    /// </summary>
    protected void ResetTemperatureSlowdown(EntityUid uid, float temperature)
    {
        if (!_temperatureSpeedQuery.TryComp(uid, out var speed))
            return;

        float? modifier = null;
        var nearest = float.PositiveInfinity;
        foreach (var (threshold, thresholdModifier) in speed.Thresholds)
        {
            if (temperature >= threshold || threshold >= nearest)
                continue;

            nearest = threshold;
            modifier = thresholdModifier;
        }

        speed.CurrentSpeedModifier = modifier;
        speed.NextSlowdownUpdate = _timing.CurTime + SlowdownApplicationDelay;
        Dirty(uid, speed);
    }
}
