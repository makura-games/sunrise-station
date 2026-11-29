using System.Numerics;
using Content.Shared.Waypointer;
using Robust.Client.Graphics;

namespace Content.Client.Waypointer;

public sealed partial class WaypointerOverlay
{
    /// <summary>
    /// Рисует исходную стрелку upstream для одной сохранённой точки, не создавая физическую цель.
    /// </summary>
    public void DrawSunriseGuidanceArrow(DrawingHandleWorld handle, WaypointerPrototype prototype,
        Vector2 playerPosition, Vector2 targetPosition)
    {
        handle.UseShader(_unshadedShader);
        DrawWaypointerArrow(prototype, Vector2.Distance(playerPosition, targetPosition), playerPosition, targetPosition, handle);
        handle.UseShader(null);
    }
}
