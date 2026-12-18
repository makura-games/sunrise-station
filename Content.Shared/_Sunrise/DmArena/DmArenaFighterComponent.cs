namespace Content.Shared._Sunrise.DmArena;

/// <summary>
/// Временное тело бойца ДМ арены.
/// </summary>
[RegisterComponent]
public sealed partial class DmArenaFighterComponent : Component
{
    // Данные боя; логика в DmArenaSystem.Fighters

    /// <summary>
    /// Правило арены бойца.
    /// </summary>
    [ViewVariables]
    public EntityUid RuleEntity;

    /// <summary>
    /// Кому засчитать убийство.
    /// </summary>
    [ViewVariables]
    public EntityUid? LastAttacker;

    /// <summary>
    /// Время последнего боя.
    /// </summary>
    [ViewVariables]
    public TimeSpan LastCombat;

    /// <summary>
    /// Время попадания брошенным предметом, чтобы отменить нокдаун от броска.
    /// </summary>
    [ViewVariables]
    public TimeSpan LastThrownHit;
}
