using Robust.Shared.Network;

namespace Content.Server._Sunrise.DmArena;

/// <summary>
/// Прежнее тело игрока, пока он на арене.
/// </summary>
[RegisterComponent]
public sealed partial class DmArenaDormantBodyComponent : Component
{
    // Данные прежнего тела; логика в DmArenaSystem

    /// <summary>
    /// Игрок, управляющий временным бойцом вместо этого тела.
    /// </summary>
    [ViewVariables]
    public NetUserId UserId;
}
