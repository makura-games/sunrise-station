using Content.Shared.Anomaly.Components;

namespace Content.Shared.Anomaly;

public abstract partial class SharedAnomalySystem
{
    private float GetAnomalyPowerModifier(AnomalyComponent component) =>
        component.CurrentBehavior is { } behavior ? ProtoMan.Index(behavior).PulsePowerModifier : 1f;

    private void RaiseAnomalySupercriticalStarted(Entity<AnomalyComponent> anomaly, TimeSpan endTime)
    {
        if (!_net.IsServer)
            return;

        var ev = new AnomalySupercriticalStartedEvent(endTime, GetAnomalyPowerModifier(anomaly.Comp));
        RaiseLocalEvent(anomaly, ref ev, true);
    }
}

/// <summary>Возникает на сервере после того, как аномалии выставлен срок окончания сверхкритической анимации.</summary>
[ByRefEvent]
public readonly record struct AnomalySupercriticalStartedEvent(TimeSpan EndTime, float PowerModifier);
