using System.Numerics;
using Robust.Client.GameObjects;

namespace Content.Shared.Waypointer;

/// <summary>
/// Совместимость исходных вызовов Waypointer с локальным Robust: интерполяция уже применена к Transform в FrameUpdate.
/// После обновления движка его собственные методы получат приоритет над этими расширениями.
/// </summary>
public static class SunriseWaypointerTransformExtensions
{
    public static Vector2 GetRenderWorldPosition(this TransformSystem system, EntityUid uid)
        => system.GetWorldPosition(uid);

    public static (Vector2 WorldPosition, Angle WorldRotation) GetRenderWorldPositionRotation(
        this TransformSystem system, EntityUid uid)
        => system.GetWorldPositionRotation(uid);
}
