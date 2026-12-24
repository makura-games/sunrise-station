namespace Content.Server._Sunrise.Encounters;

/// <summary>
/// Босс, которого вызвали вещью с <see cref="BossSummonComponent"/>. Если игроки проиграли, он не засыпает, а исчезает.
/// </summary>
[RegisterComponent, Access(typeof(BossSummonSystem))]
public sealed partial class SummonedBossComponent : Component
{
    /// <summary>
    /// Откуда он появился.
    /// </summary>
    [ViewVariables]
    public EntityUid Source;
}
