namespace Content.Shared._Sunrise.DmArena;

/// <summary>
/// Временное тело бойца ДМ арены.
/// </summary>
[RegisterComponent]
public sealed partial class DmArenaFighterComponent : Component
{
    [ViewVariables]
    public EntityUid RuleEntity;

    [ViewVariables]
    public EntityUid? LastAttacker;

    [ViewVariables]
    public TimeSpan LastCombat;

    /// <summary>
    /// Время попадания брошенным предметом, чтобы отменить нокдаун от броска.
    /// </summary>
    [ViewVariables]
    public TimeSpan LastThrownHit;
}
