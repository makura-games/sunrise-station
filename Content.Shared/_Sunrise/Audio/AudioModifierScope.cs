namespace Content.Shared._Sunrise.Audio;

/// <summary>
/// Область действия клиентского модификатора слуха.
/// </summary>
[Flags]
public enum AudioModifierScope : byte
{
    None = 0,

    /// <summary>
    /// Позиционные (мировые) игровые звуки.
    /// </summary>
    World = 1 << 0,

    /// <summary>
    /// Глобальные игровые потоки, не помеченные как неигровые.
    /// </summary>
    Global = 1 << 1,

    /// <summary>
    /// Все игровые потоки (позиционные и глобальные).
    /// </summary>
    Gameplay = World | Global,
}
