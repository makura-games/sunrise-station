namespace Content.Server._Sunrise.Encounters;

/// <summary>
/// Помнит, о победах над какими боссами на этой карте уже объявили.
/// </summary>
[RegisterComponent, Access(typeof(BossRewardSystem))]
public sealed partial class AnnouncedBossesComponent : Component
{
    /// <summary>
    /// Прозвучавшие объявления.
    /// </summary>
    [ViewVariables]
    public HashSet<LocId> Announcements = new();
}
