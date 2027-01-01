using System.Numerics;
using Content.Shared.Waypointer;
using Content.Shared.Shuttles.Components;
using Robust.Shared.Map.Components;
using Robust.Client.Graphics;

namespace Content.Client.Waypointer;

public sealed partial class WaypointerOverlay
{
    /// <summary>Разрешает фактическую цель и проверяет, нужно ли пропустить её отрисовку.</summary>
    internal bool ShouldSkipTarget(ref EntityUid target, WaypointerPrototype prototype)
    {
        return CheckForStation(ref target, prototype) || IsHiddenByIff(target);
    }

    /// <summary>Проверяет скрытие грида, не создавая IFF при отрисовке.</summary>
    internal bool IsHiddenByIff(EntityUid target)
    {
        return _entity.HasComponent<MapGridComponent>(target)
            && _entity.TryGetComponent<IFFComponent>(target, out var iff)
            && (iff.Flags & IFFFlags.Hide) != 0;
    }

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
