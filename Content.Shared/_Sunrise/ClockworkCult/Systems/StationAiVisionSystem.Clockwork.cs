using Content.Shared._Sunrise.ClockworkCult.Components;

// ReSharper disable once CheckNamespace
namespace Content.Shared.Silicons.StationAi;

public sealed partial class StationAiVisionSystem
{
    [Dependency] private EntityQuery<ClockworkAiVisionComponent> _clockworkVisionQuery = default!;
    [Dependency] private EntityQuery<ClockworkCultistComponent> _clockworkCultistQuery = default!;

    private bool CanUseClockworkVision(EntityUid source, EntityUid? viewer)
    {
        return !_clockworkVisionQuery.HasComp(source) || _clockworkCultistQuery.HasComp(viewer);
    }
}
