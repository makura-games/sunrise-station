using Robust.Shared.Serialization;

namespace Content.Shared._Sunrise.HealingCores;

[Serializable, NetSerializable]
public enum HealingCoreVisuals : byte
{
    State,
}

/// <summary>
/// Что стало с лечащим органом. У свежего состояния нет.
/// </summary>
[Serializable, NetSerializable]
public enum HealingCoreState : byte
{
    /// <summary>
    /// Закреплён и больше не портится.
    /// </summary>
    Stable,

    /// <summary>
    /// Испортился и больше не лечит.
    /// </summary>
    Decayed,
}
