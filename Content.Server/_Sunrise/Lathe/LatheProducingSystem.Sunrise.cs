// ReSharper disable once CheckNamespace
namespace Content.Server.Lathe;

public sealed partial class LatheProducingSystem
{
    private void UpdateClockworkProductionVisuals(EntityUid uid, bool producing)
    {
        var ev = new LatheProducingStateChangedEvent(producing);
        RaiseLocalEvent(uid, ref ev);
    }
}

/// <summary>
/// Поднимается на станке при запуске или остановке производства для внешних адаптеров визуалов.
/// </summary>
[ByRefEvent]
public readonly record struct LatheProducingStateChangedEvent(bool Producing);
