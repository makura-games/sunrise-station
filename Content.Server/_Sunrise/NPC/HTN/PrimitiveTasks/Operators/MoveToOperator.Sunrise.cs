// ReSharper disable once CheckNamespace
namespace Content.Server.NPC.HTN.PrimitiveTasks.Operators;

public sealed partial class MoveToOperator
{
    /// <summary>
    /// Скорость, ниже которой торможение считается завершённым.
    /// При null скорость не учитывается.
    /// </summary>
    [DataField]
    public float? BrakeMaxVelocity = 0.03f;

    /// <summary>
    /// Ключ для прямого движения к цели без поиска пути, если NPC или цель находятся вне грида.
    /// </summary>
    [DataField]
    public string DirectMoveTargetKey = "DirectMoveTarget";
}
