namespace Content.Shared._Sunrise.ClockworkCult.ItemEnchant;

public sealed partial class ClockworkItemEnchantSystem
{
    private bool CanPrepareRitualGuidance()
    {
        // Клиент не знает серверную стадию; окончательную проверку всегда выполняет сервер.
        if (!_net.IsServer)
            return true;

        var ev = new ClockworkRitualGuidanceAvailabilityEvent();
        RaiseLocalEvent(ref ev);
        return ev.Available;
    }
}

/// <summary>
/// Запрашивает серверную доступность стадии поиска ритуальной зоны.
/// </summary>
[ByRefEvent]
public record struct ClockworkRitualGuidanceAvailabilityEvent(bool Available = false);
