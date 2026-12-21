namespace Content.Server._Sunrise.Research.Components;

/// <summary>
/// Prevents a siphon from being reactivated until the toggle lock expires.
/// </summary>
[RegisterComponent]
public sealed partial class PirateResearchDataSiphonCooldownComponent : Component
{
    public TimeSpan EndsAt;
}
