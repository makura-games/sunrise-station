namespace Content.Client._Sunrise.UserInterface.Systems.JoinWindowQueue;

/// <summary>
/// Состояния клиента, в которых входному окну разрешено открываться из очереди.
/// </summary>
[Flags]
public enum JoinWindowScope : byte
{
    /// <summary>
    /// Вне подключённого состояния (главное меню или экран подключения).
    /// </summary>
    None = 0,

    /// <summary>
    /// Экран лобби.
    /// </summary>
    Lobby = 1 << 0,

    /// <summary>
    /// Игровой процесс (после спавна или при реконнекте в идущий раунд).
    /// </summary>
    Gameplay = 1 << 1,

    /// <summary>
    /// Любое подключённое состояние на сервере: лобби или игровой процесс.
    /// </summary>
    Any = Lobby | Gameplay
}
