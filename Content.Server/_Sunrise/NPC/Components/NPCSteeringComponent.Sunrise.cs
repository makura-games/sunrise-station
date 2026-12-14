// ReSharper disable once CheckNamespace
namespace Content.Server.NPC.Components;

public sealed partial class NPCSteeringComponent
{
    /// <summary>
    /// Двигаться к цели напрямую, без поиска пути.
    /// </summary>
    [ViewVariables(VVAccess.ReadWrite)]
    public bool DirectMove = false;

    /// <summary>
    /// Максимальная скорость, при которой цель считается достигнутой; null отключает проверку скорости.
    /// </summary>
    [ViewVariables(VVAccess.ReadWrite)]
    public float? InRangeMaxSpeed = null;
}
