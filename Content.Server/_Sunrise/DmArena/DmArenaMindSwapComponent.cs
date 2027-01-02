namespace Content.Server._Sunrise.DmArena;

/// <summary>
/// Подмена разума на время боя.
/// </summary>
[RegisterComponent]
public sealed partial class DmArenaMindSwapComponent : Component
{
    // Ссылки на разумы игрока; логика в DmArenaMindSwapSystem

    /// <summary>
    /// Отложенный разум игрока, восстанавливается после арены.
    /// </summary>
    [ViewVariables]
    public EntityUid OriginalMind;

    /// <summary>
    /// Временный разум, удаляется после арены.
    /// </summary>
    [ViewVariables]
    public EntityUid DisposableMind;
}
