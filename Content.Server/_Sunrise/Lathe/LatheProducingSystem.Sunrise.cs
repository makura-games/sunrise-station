using Content.Server._Sunrise.ClockworkCult.Structures;

// ReSharper disable once CheckNamespace
namespace Content.Server.Lathe;

public sealed partial class LatheProducingSystem
{
    [Dependency] private ClockworkWorkshopSystem _clockworkWorkshop = default!;

    private void UpdateClockworkProductionVisuals(EntityUid uid, bool producing)
    {
        _clockworkWorkshop.UpdateProductionVisuals(uid, producing);
    }
}
