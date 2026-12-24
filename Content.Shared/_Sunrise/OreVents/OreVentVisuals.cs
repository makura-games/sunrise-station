using Robust.Shared.Serialization;

namespace Content.Shared._Sunrise.OreVents;

[Serializable, NetSerializable]
public enum OreVentVisuals : byte
{
    State,
}

/// <summary>
/// Что сейчас происходит с рудной жилой.
/// </summary>
[Serializable, NetSerializable]
public enum OreVentState : byte
{
    /// <summary>
    /// Никто ещё не знает, что внутри.
    /// </summary>
    Hidden,

    /// <summary>
    /// Обследована и ждёт машину.
    /// </summary>
    Discovered,

    /// <summary>
    /// Идёт бурение, местные нападают на машину.
    /// </summary>
    Defending,

    /// <summary>
    /// Выдаёт руду сама.
    /// </summary>
    Tapped,
}

[Serializable, NetSerializable]
public enum OreVentRigVisuals : byte
{
    State,
}

[Serializable, NetSerializable]
public enum OreVentRigState : byte
{
    Idle,
    Working,
    Broken,
}
