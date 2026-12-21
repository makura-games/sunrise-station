namespace Content.Server._Sunrise.Research.Components;

/// <summary>
/// Marks a siphon that is running a theft cycle and holding its shuttle in place.
/// </summary>
[RegisterComponent]
public sealed partial class ActivePirateResearchDataSiphonComponent : Component
{
    public TimeSpan CycleEndsAt;

    public TimeSpan ManualDisableAllowedAt;

    public EntityUid? LockedGrid;
}
