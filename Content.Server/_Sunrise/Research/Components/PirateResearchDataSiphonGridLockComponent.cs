namespace Content.Server._Sunrise.Research.Components;

/// <summary>
/// Tracks every siphon currently preventing a shuttle grid from moving.
/// </summary>
[RegisterComponent]
public sealed partial class PirateResearchDataSiphonGridLockComponent : Component
{
    public HashSet<EntityUid> Sources = [];

    public bool WasShuttleEnabled;
}
